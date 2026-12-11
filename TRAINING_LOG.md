# Pac-Man RL Training & Engineering Log

Chronological documentation of the bugs discovered, environment/sensor fixes, reward shaping iterations, and curriculum adjustments across training runs (`pacman_ppo_05` → `pacman_ppo_13`).

---

## Phase 1 — Initial Diagnosis (`pacman_ppo_05`)

**Observed symptoms:**
- Stuck in `Lesson1_NoGhosts` (`num_ghosts = 0`) at **1.74M steps** with Mean Reward plateaued at **`~7.95`** (`threshold: 12.0`).
- Every episode timed out at `MaxStep = 4000` (`EpisodeLength.mean = 799.0` decisions at `DecisionPeriod = 5`).
- All 16 parallel Pac-Man agents were visibly trapped in the **top-right corner** of every maze.

**Root causes found & fixed:**
1. **Action space size was `4` instead of `5`** (`Assets/Scenes/Levels/OriginalLevel.unity`):
   - All 17 `BehaviorParameters` had `BranchSizes = 4` (actions `0, 1, 2, 3`), while `PacmanAgent.OnActionReceived` mapped `0 = No-op, 1 = Up, 2 = Right, 3 = Down, 4 = Left`.
   - Action `4` (`Vector2.left`) was unreachable, permanently pinning Pac-Man to the right side of the maze.
   - **Fix:** Updated `BranchSizes` and `VectorActionSize` to `5` across all 17 instances.
2. **Curriculum ghost-reset ordering bug** (`Assets/Scripts/GameHandler/GameHandler.cs`):
   - `KillPlayer()` and `NextLevel()` invoked `OnPlayerDied` / `OnBoardCleared` (which synchronously ran `EndEpisode() → OnEpisodeBegin() → SetActiveGhostCount(num_ghosts)`) and then called `ResetBoard()` *again*, re-enabling all 4 ghosts.
   - **Fix:** Only call `ResetBoard()` directly in `KillPlayer()` / `NextLevel()` when no RL agent is subscribed (`OnPlayerDied == null` / `OnBoardCleared == null`).
3. **Tile movement & wall-check timing** (`Assets/Scripts/Player/PlayerController.cs`, `OriginalLevel.unity`):
   - `FixedUpdate()` called `MovePosition` before checking `isCentered`, causing a 1-step (`0.02s`) stall at every tile center.
   - `speed = 11` drifted out of phase with `DecisionPeriod = 5`, and `CanMoveDirection` checked walls from mid-tile `transform.position`.
   - **Fix:** Evaluated tile-center turns before `MovePosition`, set `speed = 10` (`0.20` units/step = exact 1 tile per 5 `FixedUpdate`s), checked `CanMoveDirection` from `NextDestination`, and lowered `invalidMovePenalty` from `-0.005` → `-0.001`.
4. **Raycast occlusion by pellets** (`ProjectSettings/TagManager.asset`, `CollectiblePacgum.prefab`, `CollectiblePower.prefab`, `OriginalLevel.unity`, `MazeAreaGridGenerator.cs`):
   - `Physics2D.queriesHitTriggers` was enabled and pellets were on Layer `0` (`Default`), so `RayPerceptionSensorComponent2D` rays stopped on nearby dots instead of seeing walls and ghosts behind them.
   - **Fix:** Added Layer `6` (`Collectibles`), moved all pellets/energizers to Layer `6`, and excluded Layer `6` from `m_RayLayerMask`.
5. **Observation normalization with curriculum zero-padding** (`Config/pacman_ppo.yaml`, `Config/pacman_sac.yaml`):
   - All observations were already bounded in `[-1, 1]` / `[0, 1]`, while `normalize: true` accumulated zero-variance stats on the 16 zero-padded ghost features during Lesson 1.
   - **Fix:** Set `normalize: false` (LSTM memory `memory_size: 128`, `sequence_length: 64` remained enabled throughout).

---

## Phase 2 — Full Curriculum Run & Reward Balancing (`pacman_ppo_06`)

**Progress:**
- With the fixes in place, `Lesson1_NoGhosts` jumped to **`14.15` by 160k steps** and graduated into `Lesson2_OneGhost` at ~200k steps (`min_lesson_length: 100` episodes + `signal_smoothing: true`).
- After the initial shock of Ghost #1 (`-3.87` at 280k), Mean Reward climbed steadily to **`+7.5`** by 820k–900k steps (clearing ~70–80% of the board while dodging the red ghost).

**Adjustments made during `pacman_ppo_06`:**
1. **Disabled step-limit timeout when ghosts are active** (`Assets/Scripts/Player/PacmanAgent.cs`):
   - Added `noGhostsMaxStep` so `MaxStep` only applies when `num_ghosts <= 0`; when ghosts are present, `MaxStep = 0` (episodes end only on death or board clear).
2. **Lowered entropy & curriculum thresholds** (`Config/pacman_ppo.yaml`):
   - Lowered `beta` (`0.03 → 0.01`) to reduce random exploration mis-turns into ghosts.
   - Lowered `Lesson2_OneGhost` `threshold` (`12.0 → 8.0`) and `Lesson3_TwoGhosts` `threshold` (`15.0 → 10.0`) so the agent progressed into 2-ghost and 4-ghost lessons (`Lesson4_FullGame`).
3. **Incentivized strategic ghost hunting** (`PacmanAgent.cs`, `OriginalLevel.unity`):
   - Eating a frightened ghost (`+1.5`) was too small compared to `deathPenalty` (`-10.0`), so the agent ignored frightened ghosts.
   - **Fix:** Increased `ghostEatenReward` from `1.5` → **`3.5`**.
4. **Fine-tuning polish** (`Config/pacman_ppo.yaml`):
   - With all 4 ghosts active (`~20–21` mean reward at 2.7M steps), lowered `learning_rate` (`0.0003 → 0.0001`) and `beta` (`0.01 → 0.002`), pushing Mean Reward up to **`23.59`** at 3.38M steps.
5. **Stalling behavior & missing win-bonus discovery:**
   - Visually inspecting the 4-ghost policy revealed that Pac-Man rushed all 4 energizers ("apples"), ate frightened ghosts, and then ran away in safe loops instead of hunting the remaining `+0.10` dots.
   - Increased `stepPenalty` (`-0.0005 → -0.003`), which dropped reward to `17` and recovered to `~20`, **but Pac-Man still never cleared the full board**.
   - **Key insight:** Because `Lesson1_NoGhosts` graduated at `threshold: 12.0` (half the board), the agent had **never experienced `boardClearedReward` (`+15.0`)** and had never learned endgame dot-clearing navigation before ghosts were introduced.

---

## Phase 3 — Fresh Start with Mastery-First Curriculum (`pacman_ppo_07` & `pacman_ppo_08`)

**Strategy:** Start a fresh run from scratch where Lesson 1 requires **consistently clearing the entire board** (experiencing `+15.0` repeatedly) *before* Ghost #1 spawns.

**Adjustments made:**
1. **Fresh-run hyperparameters & mastery threshold** (`Config/pacman_ppo.yaml`):
   - Restored `learning_rate: 0.0003` and `beta: 0.015`.
   - Raised `Lesson1_NoGhosts` `threshold` to `30.0` (and later `45.0` after adding progressive pellet rewards).
2. **Doubled 0-ghost episode timeout** (`PacmanAgent.cs`):
   - Increased `noGhostsMaxStep` from `4000` → **`8000`** (1,600 decisions) to give Pac-Man plenty of time to clear all 240 pellets in Lesson 1.
3. **Progressive pellet rewards** (`PacmanAgent.cs`, `OriginalLevel.unity`):
   - Late-game scattered dots were too far apart across empty corridors to justify chasing for a flat `+0.10`.
   - **Fix:** Scaled `OnPelletEatenHandler` reward from **`1×` (`+0.10`) at start up to `3×` (`+0.30`)** as remaining pellets approach zero, and eased `stepPenalty` (`-0.003 → -0.0015`).
   - Result: Pac-Man began clearing the entire board (`Mean Reward: 52.80` at Step 480k).
4. **Last-pellet deactivation bug** (`Assets/Scripts/Collectibles/CollectiblePacGum.cs`, `CollectiblePower.cs`):
   - Observed empty boards with zero visible pills failing to restart.
   - **Root cause:** `CollectiblePacGum.OnTriggerEnter2D` called `gh.DecrementPacGumNumber()` *before* `gameObject.SetActive(false)`. On the 240th pellet, `DecrementPacGumNumber()` synchronously triggered `NextLevel() → OnBoardCleared → EndEpisode() → OnEpisodeBegin() → ResetBoard() → ResetPellet()`, and then `SetActive(false)` immediately disabled that 240th pellet in the newly reset episode—leaving only **239/240** active pellets so the next episode could never reach `0`.
   - **Fix:** Moved `gameObject.SetActive(false)` **before** `gh.DecrementPacGumNumber()` (and before `gh.SwitchingFrightenedMode()` in `CollectiblePower.cs`).
   - Result: Every board clear now resets all 240 pellets cleanly, allowing the agent to reliably master Lesson 1 and advance to face Ghost #1.

---

## Phase 4 — 4-Ghost Plateau & Pure-RL Observation Upgrade (`pacman_ppo_09` → `pacman_ppo_10`)

**Observed in `pacman_ppo_09`:**
- Reached `Lesson4_FullGame` (4 ghosts) cleanly with `Mean Reward: ~33–34` (`Std: ~4.3–5.8`).
- Lowering `beta` (`0.015 → 0.005`) pushed the 4-ghost average up to **`~35.5–36.7`** (`Std: ~4.1–5.1`) by 3.76M steps—consistently clearing ~85–90% of the board and hunting ghosts, but still plateauing short of regular full-board wins (`~74–85` reward).

**Root cause (observation blind spots, not hyperparameters):**
- The agent could not see **which direction each ghost was heading** (approaching vs. walking away), making 4-ghost pincer traps hard to avoid.
- The agent had no observation of **its own `(x, y)` position** in the maze or the **distance** to the nearest remaining pellet.
- We intentionally skipped BFS pathfinding to keep the setup **100% pure RL** (only raw perceptual state a human sees).

**Changes implemented for `pacman_ppo_10` (`28 → 39` floats):**
1. **`GhostAiMovement.cs`:** Exposed `CurrentDirection` (normalized heading).
2. **`PacmanAgent.cs`:** Added Pac-Man normalized `(x, y)` (+2), normalized distance to nearest pellet (+1), and `(dx, dy)` heading for all 4 ghosts (+8).
3. **`OriginalLevel.unity` & `MazeAreaGridGenerator.cs`:** Updated `VectorObservationSize` from `28` → **`39`** across all 17 `BehaviorParameters`.
4. **`Config/pacman_ppo.yaml`:** Restored `beta: 0.015` for the fresh `pacman_ppo_10` run (`Lesson1: 45.0`, `Lesson2: 25.0`, `Lesson3: 25.0`).

---

## Phase 5 — Spatial Vision CNN & Observation Bug Fixes (`pacman_ppo_11`)

**Observed in `pacman_ppo_10`:**
- Plateaued at **`~27–30` Mean Reward** (`0%` wins) in `Lesson4_FullGame` from 2.5M → 2.94M steps.

**Root causes found & fixed:**
1. **Spatial blindness (39 Euclidean floats):** Pac-Man could only check walls 1 tile away and saw straight-line Euclidean vectors to pellets/ghosts—a ghost 2 tiles away behind a wall looked identical to a ghost 2 tiles away in the same corridor.
   - **Fix:** Added a custom zero-physics **`15×15×5` local grid sensor** (`Assets/Scripts/Player/PacmanGridSensorComponent.cs`) centered on Pac-Man (`Walls`, `Pellets`, `Energizers`, `Dangerous Ghosts`, `Frightened Ghosts`) with cached static wall grids and collectible cell coordinates.
   - Switched `vis_encode_type` to **`match3`** (preserves 1-tile corridor precision), enabled `normalize: true`, and removed LSTM `memory`.
2. **`FrightenedTimerRemaining` bug (`GameHandler.cs`):** Returned `10.0s` (`1.0` normalized) whenever frightened mode was *inactive* because `_frightenTimer` was `0f`.
   - **Fix:** Return `0f` when `!_switcherModeTimerPaused`.
3. **Ghost mode ambiguity (`PacmanAgent.cs`):** `Eaten` (harmless eyes) and `LeavingHouse` ghosts shared the same `0.0` flag as lethal `Chase` ghosts.
   - **Fix:** Encoded ghost mode as `+1.0` (Frightened), `-1.0` (Dangerous: `Chase`/`Scatter`), `0.0` (Harmless/inactive).
4. **5× penalty multiplication (`PacmanAgent.cs`):** `TakeActionsBetweenDecisions: 1` with `DecisionPeriod: 5` applied `stepPenalty` and `invalidMovePenalty` 5× per decision.
   - **Fix:** Disabled `TakeActionsBetweenDecisions` automatically in `PacmanAgent.Awake()`.
5. **Headless build setup (`EditorBuildSettings.asset`):** Moved `OriginalLevel.unity` to scene index `0` so standalone `--no-graphics` builds (`Builds/PacManUnity.exe`) train smoothly without Editor GUI stalls.

**Result (`pacman_ppo_11`):**
- Mean Reward jumped from **`~28` → `~47.6`** (`Peak: 48.55` at 1.64M steps), but watching inference revealed a **short-horizon local optimum**: Pac-Man rushed all 4 energizers immediately to farm `+3.50` ghost rewards, leaving zero energizers for late-game escapes (`0%` wins).

---

## Phase 6 — Balanced Rewards & Horizon Extension (`pacman_ppo_12`)

**Changes implemented:**
1. **Reward rebalancing (`PacmanAgent.cs`, `OriginalLevel.unity`):**
   - `energizerReward`: `0.50` → **`0.00`** (energizers do not count toward board clear; treat as a survival tool rather than a turn-1 jackpot).
   - `ghostEatenReward`: `3.50` → **`1.00`** (rewards tactical ghost clears without hijacking the objective).
   - `boardClearedReward`: `15.0` → **`25.0`**; `deathPenalty`: `-10.0` → **`-8.0`** (prevents timid stalling).
   - Added `Custom/WinRate` TensorBoard logging (`1.0` on board clear, `0.0` on death).
2. **Longer planning horizon & entropy tuning (`Config/pacman_ppo.yaml`):**
   - Increased `gamma` (`0.99` → **`0.995`**) and `time_horizon` (`256` → **`512`**).
   - Lowered `beta` (`0.008` → **`0.0025`**) at 820k steps after noticing `Policy/Entropy` rising to `0.874`.

**Result (`pacman_ppo_12`):**
- Achieved the **first Full-Game (4-ghost) wins** (`4–11.1%` win rate; Mean Reward `~40–42.5` on the new scale, clearing ~93–96% of the board on losses).
- Diagnosed the final two bottlenecks:
  1. **Endgame blind spot:** When only ~10 scattered pellets remained outside the `15×15` (`±7` tile) window, the local pellet channel went completely blank.
  2. **Entropy floor at `~0.688 ≈ ln(2)`:** Action `0` (`No-Op`) and pressing the current direction were 100% redundant, causing the policy to split 50/50 between them.

---

## Phase 7 — Pure-RL Multi-Scale Vision & Action Masking (`pacman_ppo_13` — Final PPO Model)

**Strategy:** Solve the endgame blind spot and entropy floor using **100% pure RL** (zero BFS or hand-crafted pathfinding).

**Changes implemented:**
1. **Multi-Scale `15×15×8` Fovea + Peripheral Grid Sensor (`PacmanGridSensorComponent.cs`):**
   - Kept the 5 high-res local `1×1` channels (`±7` tiles) and added 3 egocentric peripheral `3×3`-patch channels (`±22` tiles = `45×45` full-maze coverage) for **pellets**, **energizers**, and **dangerous ghosts**—giving full-board awareness with <1% extra CPU overhead.
2. **Discrete Action Masking (`PacmanAgent.cs`):**
   - Implemented `WriteDiscreteActionMask` to mask blocked walls and the redundant `No-Op` action (with a safe fallback so at least one action is always legal).
3. **Mastery Curriculum Thresholds (`Config/pacman_ppo.yaml`):**
   - Raised thresholds to `65.0` (0 ghosts) / `55.0` (1 ghost) / `50.0` (2 ghosts), `beta: 0.005`, `max_steps: 5,000,000`.

**Final Results (`pacman_ppo_13`, Full Game — 4 Ghosts):**
| Milestone | Mean Reward | Full-Game Win Rate | Policy Entropy |
| :--- | ---: | ---: | ---: |
| 1.14M steps | 53.60 | 39.5% | 0.104 |
| 1.70M steps | 58.52 | 47.6% | 0.092 |
| 2.72M steps | 63.68 | 66.7% | 0.077 |
| 3.78M–3.94M (steady) | ~61–66 | ~62–75% | ~0.032 |
| **3.96M steps (Peak)** | **72.01** | **89.4%** | **0.030** |

- **Outcome:** Pure-RL PPO agent progressed from `0%` wins (`~28` reward) to **`65–75%` steady / `89.4%` peak win rate** against all 4 classic Pac-Man ghosts (near the `~74–76` typical-win ceiling).

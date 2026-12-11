# PacMan-RL (Unity ML-Agents PPO)

<div align="center">
    <img src="https://img.shields.io/badge/Unity-100000?style=for-the-badge&logo=unity&logoColor=white" alt="UnityLogo" style="height: 44px"/>
    <img src="https://img.shields.io/badge/C%23-239120?style=for-the-badge&logo=c-sharp&logoColor=white" alt="CsharpLogo" style="height: 44px"/>
    <img src="https://img.shields.io/badge/ML--Agents-PPO-blue?style=for-the-badge" alt="MLAgentsLogo" style="height: 44px"/>
    <img src="https://img.shields.io/badge/PyTorch-EE4C2C?style=for-the-badge&logo=pytorch&logoColor=white" alt="PyTorchLogo" style="height: 44px"/>
</div>

A **pure Reinforcement Learning** Pac-Man agent trained with **PPO** (Unity ML-Agents + PyTorch) on the full classic 4-ghost Pac-Man game—using **multi-scale spatial vision (`15×15×8` CNN)**, **discrete action masking**, and a **4-stage ghost curriculum** (no BFS, pathfinding, or hand-crafted heuristics).

---

## Final PPO Results (`pacman_ppo_13` — Full 4-Ghost Game)

- **Peak Full-Game Win Rate:** **89.4%** (`Mean Reward: 72.01` at 3.96M steps, vs. ~74–76 typical 100%-win ceiling)
- **Steady Full-Game Win Rate (3.78M–3.96M):** **~62–75%**
- **Final Policy Entropy:** **0.030**
- **Parallel Training:** 17 self-contained `PacManArea` mazes running in parallel with 0.0s episode resets (`Builds/PacManUnity.exe --no-graphics`).

For the complete engineering progression across runs (`pacman_ppo_05` → `pacman_ppo_13`), bugs fixed, and ablations, see **[TRAINING_LOG.md](TRAINING_LOG.md)**.

---

## RL Architecture

### 1. Observations (100% Pure Perception)
- **Multi-Scale `15×15×8` Grid Sensor** ([PacmanGridSensorComponent.cs](Assets/Scripts/Player/PacmanGridSensorComponent.cs)):
  - Zero-physics `ISensor` using pre-cached Tilemap walls and collectible cell coordinates, processed by ML-Agents' `match3` CNN encoder.
  - **Channels 0–4 (Local Fovea `1×1` tile/cell, `±7` tiles):** Walls, Pellets, Energizers, Dangerous Ghosts (`Chase`/`Scatter`), Frightened Ghosts.
  - **Channels 5–7 (Peripheral Vision `3×3` tiles/cell, `±22` tiles = full `45×45` maze coverage):** Pellets, Energizers, Dangerous Ghosts.
- **39-Float Vector Observation** ([PacmanAgent.cs](Assets/Scripts/Player/PacmanAgent.cs)):
  - Normalized Pac-Man `(x, y)`, current heading, 4 immediate wall flags, relative vectors to nearest pellet/energizer, per-ghost `(dx, dy, dist, mode, dirX, dirY)` with distinct `+1` frightened / `-1` dangerous / `0` harmless encoding, normalized frightened timer remaining, and remaining pellet ratio.

### 2. Action Space & Masking
- **5 discrete actions** (`0: No-Op`, `1: Up`, `2: Right`, `3: Down`, `4: Left`), evaluated once per tile (`DecisionPeriod = 5`, `speed = 10`, `fixedDeltaTime = 0.02`, `TakeActionsBetweenDecisions = false`).
- **Action Masking (`WriteDiscreteActionMask`):** Masks blocked wall directions and the redundant `No-Op` action so only legal cardinal moves are sampled.

### 3. Reward Shaping
| Event | Reward | Notes |
| :--- | ---: | :--- |
| Standard Pellet (×240) | `+0.10 → +0.30` | Scales `1× → 3×` linearly as remaining pellets drop (`+48.0` total) |
| Energizer (×4) | `0.00` | Treated as a tactical survival tool (not a turn-1 jackpot) |
| Frightened Ghost Eaten | `+1.00` | Rewards tactical ghost clears without hijacking board clearing |
| Board Cleared (Win) | `+25.00` | Terminal win bonus + logs `Custom/WinRate = 1.0` |
| Caught by Ghost (Loss) | `-8.00` | Terminal death penalty + logs `Custom/WinRate = 0.0` |
| Step / Invalid Move | `-0.0015` / `-0.001` | Encourages efficient clearing |

### 4. Curriculum (`Config/pacman_ppo.yaml`)
1. **`Lesson1_NoGhosts`** (`num_ghosts = 0`, threshold `65.0`) — Master full-board clearing (all 240 pellets).
2. **`Lesson2_OneGhost`** (`num_ghosts = 1`, threshold `55.0`) — Learn evasion + energizer timing.
3. **`Lesson3_TwoGhosts`** (`num_ghosts = 2`, threshold `50.0`) — Handle multi-ghost pincer avoidance.
4. **`Lesson4_FullGame`** (`num_ghosts = 4`) — Full classic Pac-Man with Blinky, Pinky, Inky, and Clyde.

---

## Training & Inference

### Train Headless (Recommended)
1. Build the Windows standalone executable in Unity with `Assets/Scenes/Levels/OriginalLevel.unity` at scene index `0` into `Builds/PacManUnity.exe`.
2. Run ML-Agents PPO:
```powershell
mlagents-learn Config/pacman_ppo.yaml --run-id=pacman_ppo_13 --env=Builds/PacManUnity.exe --no-graphics
```
3. Monitor reward, entropy, and `Custom/WinRate` in TensorBoard:
```powershell
tensorboard --logdir results
```

### Watch a Trained Model in Unity
1. Copy a checkpoint `.onnx` (e.g. `results/pacman_ppo_13/PacmanAgent.onnx`) into `Assets/Models/`.
2. Select a `Player` in `OriginalLevel.unity` → **Behavior Parameters**:
   - Set **Behavior Type** to **`Inference Only`**.
   - Assign the `.onnx` asset to **Model**.
3. Press **Play**.

---

## Key Project Files

```text
PacMan-RL/
├── Config/
│   └── pacman_ppo.yaml                      # Final PPO + match3 CNN + curriculum config
├── Assets/Scripts/
│   ├── Player/
│   │   ├── PacmanAgent.cs                   # Observations, action masking, rewards, curriculum
│   │   ├── PacmanGridSensorComponent.cs     # Zero-physics 15x15x8 multi-scale grid sensor
│   │   └── PlayerController.cs              # Tile-aligned grid movement
│   ├── GameHandler/
│   │   ├── PacManArea.cs                    # Self-contained parallel training area
│   │   └── GameHandler.cs                   # Board reset, ghost mode timers, events
│   └── Ghosts/
│       └── GhostAiMovement.cs               # Classic Pac-Man ghost AI (Blinky/Pinky/Inky/Clyde)
├── results/                                 # Saved checkpoints, ONNX models, TensorBoard logs
├── TRAINING_LOG.md                          # Full chronological RL engineering log
└── README.md
```

---

## Credits

Built on top of the open-source [PacManUnity](https://github.com/Im-Rises/PacManUnity) game by **Quentin MOREL (`@Im-Rises`)**, refactored for parallel Unity ML-Agents RL training.

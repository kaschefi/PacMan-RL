# Pac-Man RL Project Plan (PPO vs. SAC)

## Phase 1: Pre-Training Sanity Check (Once)
1. **Verify Scene & Prefabs in Unity:**
   - Open your training scene in Unity Editor.
   - Run **`Tools > PacMan RL > Run Parallel Prefab Verification Test`** and confirm all 6 checks pass.
   - Ensure the scene is in **Parallel Grid** mode (16x mazes) via **`Tools > PacMan RL > Generate Parallel Mazes Grid`**.
2. **(Optional) Build a Headless Executable:**
   - For faster training without Editor overhead, build the project (`File > Build Settings`) to e.g. `Builds/PacManRL.exe`. You can also train directly in the Editor first to watch it work.

---

## Phase 2: Run Training (Split Between You & Your Partner)
3. **Person 1 — Train PPO:**
   ```powershell
   mlagents-learn Config/pacman_ppo.yaml --run-id=pacman_ppo_01
   ```
   *(Add `--env=Builds/PacManRL.exe --no-graphics` if using a build, or press **Play** in the Editor when prompted.)*

4. **Person 2 — Train SAC:**
   ```powershell
   mlagents-learn Config/pacman_sac.yaml --run-id=pacman_sac_01
   ```

5. **Monitor Live in TensorBoard:**
   ```powershell
   tensorboard --logdir results
   ```
   - Watch **`Environment/Lesson`** (to confirm progression 0 → 1 → 2 → 4 ghosts) and **`Environment/Cumulative Reward`**.
   - If an agent gets stuck on a lesson for too long, you can slightly lower that lesson's `threshold` in the YAML and resume with `--resume`.

---

## Phase 3: Evaluate Trained Models in Unity
6. **Test Inference in Single-Arena Mode:**
   - Switch to **Mode: Single Arena** in **`Tools > PacMan RL > Generate Parallel Mazes Grid`**.
   - Assign the exported `.onnx` model (from `results/pacman_ppo_01/PacmanAgent.onnx` or `results/pacman_sac_01/PacmanAgent.onnx`) to `BehaviorParameters > Model` on `PacmanAgent`, set **Behavior Type** to `Inference Only`, and press **Play** to watch and record gameplay.

7. **Benchmark Both Models:**
   - Record key metrics for both PPO and SAC over 20–50 episodes:
     - **Win rate** (% of boards cleared)
     - **Average score / cumulative reward**
     - **Average episode length** (survival time)

---

## Phase 4: Final Report / Presentation
8. **Compile Your Comparison:**
   - Export TensorBoard charts comparing **PPO vs. SAC** on:
     - Reward vs. Steps (sample efficiency)
     - Reward vs. Wall-clock time (training speed)
     - Curriculum progression speed (`Environment/Lesson`)
   - Include your gameplay recordings and explain *why* PPO and SAC behaved differently (on-policy parallel throughput vs. off-policy replay buffer).

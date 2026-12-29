# DarkTowerTron — Roadmap & TODO

Single source of truth for active phases, deferred polish, and architectural debt.

---

## Phase 1 — Stabilize & Clean the Core
- [x] Stabilize Git repository (`.gitattributes`, Git LFS for binary media, ignore `docs/export/`, clean `main`).
- [x] Fix core runtime bugs (`DamageReceiver` double-death, `PoolService` duplicate-despawn guard, `WaveService` essential double-count & per-instance tracking, `TimeService` registration & hitstop safety, `PlayerStats`/`PlayerDodge` duration vs cooldown, `PluggableAIController` `IPoolable` reset, `GameSession` startup music & input disposal, `AudioService` zero-alloc/realtime/null-camera fixes, `PaletteService` re-enable registration, `KinematicMover` cached buffer).
- [x] Fix playtest bugs (`UIManager`/`UIView`/`ResultScreen` Game Over flow, `EnemyVisuals` black-on-spawn for pooled enemies).
- [x] Add `.asmdef` boundaries (`DarkTowerTron.Runtime`, `DarkTowerTron.Input`, `DOTween.Modules`, 3 Editor assemblies, EditMode & PlayMode test assemblies).
- [x] Archive superseded prototype docs into `Assets/Doc/Archive/` and update `.github/copilot-instructions.md` + `Assets/Doc/LLM/coding_standards.md`.
- [x] Verify Unity Editor recompiles cleanly with the new `.asmdef` files and commit generated `.meta` files.

---

## Phase 2 — Unity CLI + Automated Test Foundation
- [x] Create local PowerShell test runner script (`scripts/run-unity-tests.ps1`) wrapping `Unity.exe -batchmode -runTests` for EditMode and PlayMode.
- [x] Add **EditMode** validators:
  - Missing script / broken prefab reference checks.
  - `WaveDefinitionSO` validation (non-null prefabs, `DamageReceiver` present, valid counts/rates).
  - `Zone` / `TileInfo` / `TileSocket` grid snap & boundary checks (module `Zone.tileSize` & `wallSet` validated; tile snap/boundary checks can expand in Phase 4).
- [x] Add **PlayMode** core tests:
  - `DamageReceiver` single-death dispatch (`Kill(true)`, `Kill(false)`, natural HP depletion).
  - `PoolService` duplicate-despawn guard & clean reuse.
  - `WaveService` Elimination & Reinforcement completion (zero deadlock).
  - `PluggableAIController` state reset across pooled spawn/despawn cycles.
  - `TimeService` registration, hitstop save/restore, and `SetTimeScale` cancellation.

---

## Phase 3 — `IPlayerInput`, Telemetry & Stress Bots
- [x] Extract `IPlayerInput` interface so `HumanInputSource` (`PlayerInputHandler`) and `BotInputSource` plug identically into `PlayerController`.
- [x] Implement shared per-run JSONL `RunTelemetryLogger` (`controllerId`, scene, seed, TTFD, staggerKillRatio, Focus/Overdrive economy, Grit/Hull samples, distanceTraveled, stuckSeconds).
- [x] Add test-time `SimulationMonitor` watchdogs (stuck detection, OOB/NaN/VoidFall, error/exception auto-fail).
- [x] Add event-triggered camera snapshot capture (`RenderTexture` → PNG, safely skipped under `-nographics`).
- [x] Build initial bot personas (`BotInputSource` + `BotPersonaConfig`): Traversal (obstacle avoidance), Kiter, Stagger-Hunter, Chaos Fuzzer, and LevelRunner (hybrid traversal + combat + gap-dashing).
- [x] Build live `0_Intro` stress harness (`LiveSceneStressTests` + `LevelRouteBuilder` + `-WithGraphics` PNG snapshots + `scripts/compare-telemetry.ps1`). Fixed `AudioDebugUI.Start()` NRE caught on first live run.
- [x] Add Architect boss pattern-probe bot (phase transitions, hand lifecycle, dodgeability probe).
- [ ] Calibrate mid-skill bot reaction delay & aim noise against 3–5 human baseline runs (ready to compare in `Assets/Scenes/Tests/Arena_Gauntlet_01.unity` via `scripts/compare-telemetry.ps1 -Scene Arena_Gauntlet_01`).

---

## Phase 4 — Co-Design Pipelines (Maps & Blender CLI)
- [x] Design readable JSON/ASCII `ZoneBlueprint` schema for co-designing modular 5×5m rooms in chat.
- [x] Build `ZoneBuilder` Editor/CLI generator that instantiates `Tile_*_5x5` prefabs, fills `TileSocket` walls, wires `ArenaController` + `ArenaGate`s, and exports a top-down preview PNG.
- [x] Add reusable arena template scene (`Assets/Scenes/Templates/Template_Arena.unity`), `ZoneSceneBuilder` playable scene assembly, automatic `Human` telemetry logging in `GameSession`, and multi-wave `Arena_Gauntlet_01` test scene.
- [x] Add gap-aware blueprints (`'G'` / `'V'`), integer-snapped even/odd grid centering, `BP_Traversal_01.json` → `Arena_Traversal_01.unity`, and `TraversalCoursePlayModeTests`.
- [x] Add wide aerial anchor chasm reachability (`'V'` over `10–15m` gaps), instant `Dash → Glory Kill → Dash` cooldown reset, `BotInputSource.TryAnchorGapZip()`, and S-curve traversal test (`BP_Traversal_02_AnchorTurn.json` → `Arena_Traversal_02.unity`).
- [ ] Establish Blender headless Python CLI draft `.fbx` workflow aligned with 5×5m snap conventions and `PaletteService` material slots.

---

## Polish & Audio Backlog
- [x] **Room 2 music transition delay/cut (dual-deck crossfade):** Upgraded `MusicManager` to A/B dual-deck 4-stem crossfade with `PlayScheduled(AudioSettings.dspTime + 0.05)` (Vorbis streaming import tuning on `.wav` stems still optional polish).
- [x] Snap `CameraRig` to player on `MovePlayerToStart()` so frame 0 doesn't peek across the floor edge.
- [x] Wire Focus combat decay (`Event_Wave_Started`), spawn telegraph ring (`VFX_Spawn_Ring.prefab`), and hit/death `FeedbackConfigurationSO` assets (VFX/SFX/Shake/HitStop) on Player & 4 enemy prefabs.
- [ ] Repair `Prop_Explosive_Barrel.prefab`: replace missing material GUID (`1a0fad096e911c14fab81f73ccd6ac38`, renders magenta) and wire `DamageReceiver` + `EnemyVisuals` (`Enemy_Visual_Default.asset`) required by `Prop_Explosive.cs`.
- [x] Fix `Prop_Gate_Laser.prefab` open retraction height (`_openLocalPos.y`: `-2` → `-3`) and toggle `_movingPart` colliders in `ArenaGate` so opened laser gates never leave a blocking curb.
- [ ] Verify exit gate wiring & close speed in `0_Intro.unity` (Arena 1 / Gap / Arena 2) so fast players cannot dash out of an uncleared room before gates lock.
- [ ] Wire `UIView` components explicitly on `GameOverPanel`, `VictoryPanel`, `PausePanel`, `TutorialPanel`, and `HUD_Group` inside `UI_Overlay_HUD.prefab` / `[SYSTEM].prefab` (keeping `UIManager` runtime auto-resolution strictly as fallback).
- [ ] Update stale `m_TargetAssemblyTypeName` strings in `UI_Overlay_HUD.prefab` (`DarkTowerTron.Managers.GameSession` → `DarkTowerTron.Systems.GameModes.GameSession`).
- [ ] Prune legacy remote branches on GitHub (`origin/feature/modular-level-design`, `origin/origin/feature/service-locator`).

---

## Architectural Debt (Deferred)
- [ ] Split `DarkTowerTron.Runtime` into `Core` / `Systems` / `Gameplay` assemblies once cross-layer dependencies are decoupled (`Core -> Systems/Gameplay`: `BootLoader`, `TimeFreezeCommand`, `GateDebugger`, `CameraShakeCommand`; `Systems <-> Gameplay`: service interfaces vs `GameModes`/`WaveService`).
- [ ] Remove legacy unused `EnemyBaseAI.cs`.
- [ ] Rename `Assets/_Project/Core/Utiities` → `Utilities` (with `.meta` preserved).
- [ ] Replace remaining static `Instance` singletons (`PlayerController`, `CameraRig`, `CameraShaker`).
- [ ] Stop `PaletteService` (`[ExecuteAlways]`) from dirtying `.mat` assets on disk in Edit Mode.
- [ ] Evaluate GitHub Actions CI (`game-ci` or lightweight lint/doc checks) once local Phase 2 test suite is green.

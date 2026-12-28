# DarkTowerTron - AI & Contributor Instructions

## Project Overview
Fast-paced isometric/top-down arena shooter built in **Unity 2022.3.62f3** (URP 14.0.12). Push-forward combat loop: stagger enemies with Gun/Beam weapons, execute staggered enemies ("Glory Kill") to restore **Grit** and **Focus**, spend Focus on **Blitz/Dash** (with optional projectile reflection/parry), and push into **Overdrive**.

* **Key Packages:** URP `14.0.12`, Input System `1.14.2`, Cinemachine `2.10.5`, TextMeshPro `3.0.7`, Timeline `1.7.7`, Test Framework `1.1.33`, Recorder `4.0.3`, **DOTween** (`Assets/Plugins/Demigiant/DOTween/`).
* **Primary Build Scene:** `Assets/Scenes/Levels/0_INTRO/0_Intro.unity`.
* **Living Docs:**
  * Architecture & standards: [coding_standards.md](../../Assets/Doc/LLM/coding_standards.md)
  * Roadmap & deferred backlog: [TODO.md](../../docs/TODO.md)
  * Manual validation checklist: [Tests.md](../../Tests/Tests.md)
  * Legacy prototype docs are archived in `Assets/Doc/Archive/` — **do not** treat them as active specs.

---

## Folder & Assembly Structure

All game code lives under `Assets/_Project/`:

```text
Assets/
├── _Project/
│   ├── DarkTowerTron.Runtime.asmdef        (All runtime code under Core, Gameplay, Systems)
│   ├── Core/                               (Services, Events, Data SOs, AudioSystem, Feedback, Physics, Patterns, Debugging)
│   │   └── Editor/                         (DarkTowerTron.Core.Editor.asmdef)
│   ├── Gameplay/                           (AI, Cameras, Combat, Enemies, Environment, Player, Visuals)
│   │   └── Environment/Editor/             (DarkTowerTron.Gameplay.Editor.asmdef)
│   ├── Systems/                            (Bootstrapper, GameModes, Level, Narrative, Persistence, Score, Stats, TimeManagement, UI, VFX, Visuals, Waves, Debugging)
│   │   └── Persistence/Editor/             (DarkTowerTron.Systems.Editor.asmdef)
│   └── Tests/
│       ├── EditMode/                       (DarkTowerTron.Tests.EditMode.asmdef)
│       └── PlayMode/                       (DarkTowerTron.Tests.PlayMode.asmdef)
├── Data/                                   (ScriptableObject assets: AI, Audio, Bosses, Enemies, Events, Feedback, Narrative, Perks, Player, Visuals, Waves)
├── Prefabs/                                (Combat, Enemies, Environment, Paths, Player, SFX, Systems, UI)
├── Scenes/                                 (Levels/0_INTRO/0_Intro.unity, ARENA_Creation.unity, prototypes)
├── Settings/Input/                         (DarkTowerTron.Input.asmdef — generated GameControls)
└── Plugins/Demigiant/DOTween/Modules/      (DOTween.Modules.asmdef — UI/Audio extension methods)
```

---

## Core Architectural Patterns

### 1. Bootstrapping & `ServiceLocator`
* `BootLoader.cs` (`[RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]`) spawns `Assets/_Project/Core/Resources/[GlobalSystems].prefab` carrying `Bootstrapper.cs`.
* Services implement `IGameService` and register into `ServiceLocator`:
  * `IAudioService`, `IPoolService`, `IPersistenceService`, `IScoreService`, `IVFXService`, `IPaletteService`, `IWaveService`, `ITimeService`.
* **Lookup Rule:** Prefer `ServiceLocator.TryGet<T>(out var service)` whenever a service may be absent (e.g., isolated scenes/tests). `ServiceLocator.Get<T>()` **throws an exception** if the service is missing.
  ```csharp
  if (ServiceLocator.TryGet<IAudioService>(out var audio))
  {
      audio.PlaySFX(clip, transform.position, 1f);
  }
  ```

### 2. Event Channels (ScriptableObjects)
* Prefer ScriptableObject Event Channels (`Assets/_Project/Core/Events/`, asset instances in `Assets/Data/Events/`) over static C# events.
* Subscribe in `OnEnable()` and unsubscribe in `OnDisable()`.

### 3. Object Pooling (`IPoolService` + `IPoolable`)
* Never `Destroy()` frequently spawned objects (projectiles, enemies, VFX, floating text). Use `IPoolService.Spawn(...)` / `IPoolService.Despawn(...)`.
* `PoolService` guards against duplicate despawns (`_inPoolIds`) and cancels delayed despawns on scene clear.
* Any pooled component holding mutable state or DOTween tweens **must** implement `IPoolable` (`OnSpawn()` / `OnDespawn()`):
  * Reset runtime state in `OnSpawn()` (do **not** rely solely on `Start()` — pooled reuse skips `Start()`, and `OnSpawn()` runs before `Start()` on first spawn).
  * Call `transform.DOKill()` / stop coroutines in `OnDespawn()`.

### 4. Combat, Damage & Feedback
* Unified damage pipeline: `DamageReceiver` wraps `VitalityModule` + `StaggerModule` and implements `IDamageable`, `IAimTarget`, `IPoolable`, `ICombatTarget`.
* `DamageReceiver` uses a `_deathDispatched` guard so `Kill(bool rewardPlayer)` and `HandleVitalityDeath()` dispatch death exactly once.
* Projectiles (`Projectile.cs`) use `IMovementStrategy` (`Linear`, `Homing`, `SineWave`) and implement `IReflectable`.
* Juice (SFX, VFX, camera shake, hitstop) is authored as `FeedbackConfigurationSO` + `FeedbackCommand` assets (`PlaySoundCommand`, `SpawnVFXCommand`, `CameraShakeCommand`, `TimeFreezeCommand`).
* Route time scale and hitstop through `ITimeService` (not raw `Time.timeScale` mutations).

### 5. Enemy AI (`PluggableAIController` + Context Steering)
* State machine: `PluggableAIController` (`IPoolable`) runs `AIState` assets composed of `AIAction` and `AIDecision` ScriptableObjects.
* Steering: `ContextSolver` combines 8-direction interest/danger maps from `Detector` and `SteeringBehavior` assets.
* Movement: custom capsule-sweep `KinematicMover` (`Assets/_Project/Core/Physics/KinematicMover.cs`).

### 6. Adaptive Audio
* `AudioService` + `MusicManager` manage pooled SFX (using `WaitForSecondsRealtime`) and 4-stem adaptive music driven by `MusicProfileSO` (`DynamicMusicProfileSO`, `StaticMusicProfileSO`).
* Use zero-allocation `FillLayerVolumes(intensity, buffer)` in per-frame updates.

### 7. Modular Environment
* Discrete **5×5m grid**: `Zone`, `TileInfo`, `TileSocket` (`Assets/_Project/Gameplay/Environment/`).
* Modular prefabs live in `Assets/Prefabs/Environment/Tiles/Modular/` and `Assets/Prefabs/Environment/Modules/`.
* JSON/ASCII co-design blueprints live in `Assets/Data/Blueprints/*.json` (`ZoneBlueprint` + `ZoneBlueprintValidator` in `Assets/_Project/Gameplay/Environment/Blueprints/`); `ZoneWallBaker` and `ZoneBuilder` (`Assets/_Project/Gameplay/Environment/Editor/`) generate prefabs into `Assets/Prefabs/Environment/Modules/Generated/` and top-down previews into `Logs/Blueprints/`.
* `ZoneSceneBuilder` clones `Assets/Scenes/Templates/Template_Arena.unity` into playable scenes (when `outputScenePath` is set in the blueprint, along with optional `entrySpawnId` and `musicProfilePath`).
* `GameSession.BeginGame()` automatically records `Human` JSONL telemetry (`Logs/Telemetry/run_*_Human.jsonl`) whenever the player is not controlled by `BotInputSource` and no other `RunTelemetryLogger` is already recording.

---

## Coding Conventions
* **Layers/Tags/Masks:** Always use `GameConstants` (`TAG_PLAYER`, `MASK_WALLS`, etc.), never magic strings.
* **Visuals:** Use `MaterialPropertyBlock` (never `renderer.material` which creates material instances).
* **Hot Paths:** Use `Physics.*NonAlloc` and pre-allocated buffers in `Update` / loops.
* **Logging:** Use `GameLogger.Log(LogChannel.X, ...)` over raw `Debug.Log`.
* **New Scripts:** Place runtime scripts under `Assets/_Project/`, Editor scripts under an `Editor/` folder with an Editor `.asmdef`, and tests under `Assets/_Project/Tests/{EditMode,PlayMode}/`.

---

## Unity CLI Verification (Windows PowerShell 5.1)
* **Important:** Only run Unity CLI `-batchmode` when the Unity Editor UI is **closed** (otherwise the project lock blocks it). Check first:
  ```powershell
  Get-Process Unity -ErrorAction SilentlyContinue
  ```
* Automated EditMode & PlayMode test runner (results and logs written to `Logs/TestResults/`):
  ```powershell
  powershell -ExecutionPolicy Bypass -File .\scripts\run-unity-tests.ps1 -Platform All
  # Or target a single suite / filter:
  powershell -ExecutionPolicy Bypass -File .\scripts\run-unity-tests.ps1 -Platform EditMode
  powershell -ExecutionPolicy Bypass -File .\scripts\run-unity-tests.ps1 -Platform PlayMode -TestFilter "WaveServiceTests"
  # Enable rendering to capture PNG snapshots under Logs/Telemetry/Snapshots/:
  powershell -ExecutionPolicy Bypass -File .\scripts\run-unity-tests.ps1 -Platform PlayMode -TestFilter "LiveSceneStressTests" -WithGraphics
  # Compare Human vs Bot JSONL telemetry runs (optionally filtered by scene):
  powershell -ExecutionPolicy Bypass -File .\scripts\compare-telemetry.ps1 -Scene Arena_Gauntlet_01
  # Build a modular Zone prefab from a JSON/ASCII blueprint (and optional top-down preview PNG):
  powershell -ExecutionPolicy Bypass -File .\scripts\build-zone.ps1 -Blueprint Assets/Data/Blueprints/BP_Arena_Demo.json -WithGraphics
  ```
* Headless compile check (use `[System.Diagnostics.Process]::Start` so PowerShell waits reliably on `Unity.exe` and captures its exit code):
  ```powershell
  $logFile = "$env:TEMP\dtt_unity_compile.log"
  if (Test-Path $logFile) { Remove-Item $logFile -Force }
  $psi = New-Object System.Diagnostics.ProcessStartInfo
  $psi.FileName = 'C:\Program Files\Unity\Hub\Editor\2022.3.62f3\Editor\Unity.exe'
  $psi.Arguments = "-batchmode -nographics -quit -projectPath `"$PWD`" -logFile `"$logFile`""
  $psi.UseShellExecute = $false
  $p = [System.Diagnostics.Process]::Start($psi)
  $p.WaitForExit()
  Write-Output "ExitCode: $($p.ExitCode)"
  Select-String -Path $logFile -Pattern 'error CS|Compilation failed|Scripts have compiler errors'
  ```
* Shell note: Windows PowerShell 5.1 does not support `&&` / `||` — chain with `;` and check `$LASTEXITCODE`. Quote paths containing `[` or `]` (e.g. `'[SYSTEM].prefab'`) or pass `git --literal-pathspecs`.

---

## Branching & PR Convention (Lightweight)
* **Keep `main` green:** Only merge once `scripts/run-unity-tests.ps1 -Platform All` passes.
* **Branch prefixes:** `feat/<topic>`, `fix/<topic>`, `test/<topic>`, `chore/<topic>`.
* **Commits:** Conventional Commits (`feat(scope):`, `fix(scope):`, `test(scope):`, `refactor(scope):`, `docs(scope):`, `chore(scope):`).
* **PRs:** Optional for solo iterations; use GitHub PRs for larger milestone branches when review notes/summaries help, and delete merged branches promptly.

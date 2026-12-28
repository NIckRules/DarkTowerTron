# DarkTowerTron Coding Standards & Architecture

Living reference for active development under `Assets/_Project/`. Legacy pre-refactor documents are archived in `Assets/Doc/Archive/`.

---

## 1. Architectural Patterns

### A. Dependency Resolution (`ServiceLocator`)
* **Rule:** Avoid adding new static singletons (`public static T Instance`).
* **Bootstrapping:** `BootLoader` spawns `Assets/_Project/Core/Resources/[GlobalSystems].prefab` (`Bootstrapper.cs`) before the first scene loads. Services implement `IGameService` and register in `Awake()`/`OnEnable()`.
* **Active Services:** `IAudioService`, `IPoolService`, `IPersistenceService`, `IScoreService`, `IVFXService`, `IPaletteService`, `IWaveService`, `ITimeService`.
* **Usage:** Prefer `TryGet<T>` whenever a service might be absent (e.g. isolated test scenes); `Get<T>()` throws an exception if unregistered.
  * ✅ `if (ServiceLocator.TryGet<IAudioService>(out var audio)) audio.PlaySFX(...);`
  * ✅ `if (ServiceLocator.TryGet<IPoolService>(out var pool)) pool.Despawn(gameObject);`
  * ❌ `AudioManager.Instance.PlaySound(...)`

### B. Event System (ScriptableObject Channels)
* **Rule:** Avoid static C# events (`public static Action OnHit`).
* **Pattern:** Typed Event Channel ScriptableObjects under `Assets/_Project/Core/Events/` with asset instances in `Assets/Data/Events/`.
* **Naming:** `Event_[Subject]_[Verb]` (e.g. `Event_Player_Died`, `Event_EnemyKilled`).
* **Lifecycle:** Always subscribe in `OnEnable()` and unsubscribe in `OnDisable()`.

### C. Assembly Definitions (`.asmdef`)
* Runtime code under `Assets/_Project/` compiles into `DarkTowerTron.Runtime` (referencing `DarkTowerTron.Input`, `DOTween.Modules`, `Unity.InputSystem`, `Unity.TextMeshPro`, `UnityEngine.UI`).
* Input actions generated class (`Assets/Settings/Input/GameControls.cs`) compiles into `DarkTowerTron.Input`.
* DOTween UI/Audio/Physics extension modules (`Assets/Plugins/Demigiant/DOTween/Modules/`) compile into `DOTween.Modules`.
* Editor-only scripts **must** live inside an `Editor/` folder governed by an Editor-only `.asmdef` (`DarkTowerTron.Core.Editor`, `DarkTowerTron.Gameplay.Editor`, `DarkTowerTron.Systems.Editor`). Wrap any `using UnityEditor;` inside runtime scripts with `#if UNITY_EDITOR`.
* Automated tests live in `Assets/_Project/Tests/EditMode/` (`DarkTowerTron.Tests.EditMode`) and `Assets/_Project/Tests/PlayMode/` (`DarkTowerTron.Tests.PlayMode`).

### D. Pooling Contract (`IPoolable`)
* Use `IPoolService.Spawn(...)` / `IPoolService.Despawn(...)` for projectiles, enemies, VFX, and floating text.
* Do **not** rely solely on `Start()` to initialize runtime state:
  * On first spawn, `OnSpawn()` runs immediately after `Awake()`/`SetActive(true)` — *before* `Start()`.
  * On subsequent pooled spawns, `Start()` does **not** run again.
* Always reset mutable state, timers, blackboard values, and visuals in `OnSpawn()`.
* Always kill DOTween tweens (`DOKill()`) and stop coroutines/listeners in `OnDespawn()`.
* Guard one-shot events (such as death dispatch in `DamageReceiver._deathDispatched`) so a pooled object cannot trigger duplicate callbacks or duplicate despawns.

### E. Logic Separation & Data-Driven Design
* Combat stats, AI states/actions/decisions, waves, perks, feedback commands, and music profiles live in ScriptableObjects under `Assets/Data/`.
* Prefer Strategy interfaces (`IMovementStrategy`, `IMover`, `IDamageable`, `IReflectable`) so behaviors can be swapped and unit-tested cleanly.

---

## 2. Coding Standards

### A. Naming Conventions
* **Namespaces:** `DarkTowerTron.[Layer].[Feature]` (e.g. `DarkTowerTron.Gameplay.Player`, `DarkTowerTron.Systems.Waves`, `DarkTowerTron.Core.AudioSystem`).
* **Classes:** `PascalCase` (e.g. `EnemyController`, `WaveService`).
* **Interfaces:** `I` prefix + `PascalCase` (e.g. `IDamageable`, `IPoolable`, `ITimeService`).
* **Private Fields:** `_camelCase` (e.g. `_currentHealth`, `_deathDispatched`).
* **Public / Serialized Fields:** `camelCase` (Unity Inspector convention).
* **Constants:** `UPPER_SNAKE_CASE` (e.g. `TAG_PLAYER`, `MASK_WALLS`).
* **Asset Naming:** `[Type]_[Entity]_[Variant]` (e.g. `Stats_Player_Default`, `Event_Player_Died`, `Tile_Wall_Straight_5x5`).

### B. Hygiene, Safety & Zero-Alloc Hot Paths
* **Magic Strings:** Forbidden. Use `GameConstants` (`TAG_*`, `LAYER_*`, `MASK_*`).
* **Magic Numbers:** Keep gameplay tuning in ScriptableObjects (`PlayerStatsSO`, `EnemyStatsSO`, `WaveDefinitionSO`).
* **Materials:** Use `MaterialPropertyBlock` for per-instance color/flash effects; never read/write `renderer.material` at runtime.
* **Allocations:** Use `Physics.*NonAlloc` and pre-allocated buffers in `Update()` or per-frame loops (e.g. `MusicProfileSO.FillLayerVolumes(intensity, buffer)`).
* **Null & TimeScale Safety:**
  * Null-check `Camera.main`, service lookups (`TryGet`), and optional Inspector references.
  * Route time scale and hitstop through `ITimeService`; use `WaitForSecondsRealtime` for timers that must progress during pause/hitstop.
* **Logging:** Prefer `GameLogger.Log(LogChannel.X, ...)` over raw `Debug.Log`.

---

## 3. Folder Structure

```text
Assets/
├── _Project/
│   ├── DarkTowerTron.Runtime.asmdef
│   ├── Core/                  <-- Services, Events, Data SO definitions, AudioSystem, Feedback, Patterns, Physics, Debugging
│   │   ├── Editor/            <-- DarkTowerTron.Core.Editor.asmdef
│   │   └── Resources/         <-- [GlobalSystems].prefab (auto-boot)
│   ├── Gameplay/              <-- AI, Cameras, Combat, Enemies, Environment, Player, Visuals
│   │   └── Environment/Editor/<-- DarkTowerTron.Gameplay.Editor.asmdef
│   ├── Systems/               <-- Bootstrapper, GameModes, Level, Narrative, Persistence, Score, Stats, TimeManagement, UI, VFX, Visuals, Waves, Debugging
│   │   └── Persistence/Editor/<-- DarkTowerTron.Systems.Editor.asmdef
│   └── Tests/
│       ├── EditMode/          <-- DarkTowerTron.Tests.EditMode.asmdef
│       └── PlayMode/          <-- DarkTowerTron.Tests.PlayMode.asmdef
├── Data/                      <-- ScriptableObject assets
├── Prefabs/                   <-- Game prefabs (UI, Enemies, Environment, Player, Systems, Combat)
├── Scenes/                    <-- Unity scenes (0_Intro.unity, ARENA_Creation.unity, ...)
├── Settings/Input/            <-- DarkTowerTron.Input.asmdef + GameControls
└── Doc/
    ├── Archive/               <-- Superseded prototype docs
    └── LLM/coding_standards.md
```

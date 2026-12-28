using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using DarkTowerTron.Core;
using DarkTowerTron.Core.Data;
using DarkTowerTron.Core.Physics;
using DarkTowerTron.Core.Services;
using DarkTowerTron.Gameplay.Environment;
using DarkTowerTron.Gameplay.Player;
using DarkTowerTron.Gameplay.Player.Bot;
using DarkTowerTron.Systems.Telemetry;
using DarkTowerTron.Systems.TimeManagement;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DarkTowerTron.Tests.PlayMode
{
    public class GeneratedZonePlayModeTests
    {
        private const string DemoPrefabPath = "Assets/Prefabs/Environment/Modules/Generated/Env_Gen_Arena_Demo.prefab";

        private readonly List<Object> _cleanup = new List<Object>();
        private RunTelemetryLogger _telemetry;
        private SimulationMonitor _monitor;

        [TearDown]
        public void TearDown()
        {
            if (ServiceLocator.TryGet<ITimeService>(out var timeService))
                timeService.SetTimeScale(1f);
            else
                Time.timeScale = 1f;

            if (_monitor != null)
            {
                _monitor.Detach();
                _monitor = null;
            }

            if (_telemetry != null)
            {
                if (_telemetry.IsRecording) _telemetry.EndRun(survived: false);
                _telemetry = null;
            }

            for (int i = 0; i < _cleanup.Count; i++)
            {
                if (_cleanup[i] != null) Object.DestroyImmediate(_cleanup[i]);
            }
            _cleanup.Clear();
        }

        [UnityTest]
        public IEnumerator GeneratedDemoArena_TraversalBot_ReachesExit_WithZeroViolations()
        {
#if !UNITY_EDITOR
            Assert.Ignore("Requires Editor AssetDatabase to load generated zone prefab.");
            yield break;
#else
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DemoPrefabPath);
            Assert.IsNotNull(prefab, $"Generated prefab not found at '{DemoPrefabPath}'. Run scripts/build-zone.ps1 first.");

            GameObject zoneGo = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
            _cleanup.Add(zoneGo);

            Zone zone = zoneGo.GetComponent<Zone>();
            Assert.IsNotNull(zone, "Generated prefab missing Zone component.");
            Assert.IsNotNull(zone.EntryPoint, "Generated Zone missing EntryPoint.");
            Assert.IsNotNull(zone.ExitPoint, "Generated Zone missing ExitPoint.");

            // Pure traversal test: disable encounter trigger/controller (WaveService is scene-scoped) and keep gates unlocked
            foreach (var trig in zoneGo.GetComponentsInChildren<EncounterTrigger>(true))
                trig.gameObject.SetActive(false);

            foreach (var ctrl in zoneGo.GetComponentsInChildren<ArenaController>(true))
                ctrl.enabled = false;

            foreach (var gate in zoneGo.GetComponentsInChildren<ArenaGate>(true))
                gate.Unlock();

            var (player, bot) = CreateTestPlayer(zone.EntryPoint.position + Vector3.up * 0.05f);

            var route = new List<Vector3> { zone.ExitPoint.position };
            bot.Configure(BotPersonaConfig.CreateTraversal(101), route);

            var rigGo = new GameObject("GeneratedZoneTestRig");
            _cleanup.Add(rigGo);

            _telemetry = rigGo.AddComponent<RunTelemetryLogger>();
            _telemetry.sampleIntervalSeconds = 0.1f;
            _telemetry.writeToDisk = false;

            _monitor = rigGo.AddComponent<SimulationMonitor>();
            _monitor.stuckTimeThreshold = 3.0f;
            _monitor.minValidY = -10f;
            _monitor.captureSnapshotsOnViolation = false;
            _monitor.failOnLogErrors = true;

            _telemetry.BeginRun(player, seed: 101);
            _monitor.Attach(player, _telemetry);

            yield return null;

            if (ServiceLocator.TryGet<ITimeService>(out var timeService))
                timeService.SetTimeScale(4f);
            else
                Time.timeScale = 4f;

            float simElapsed = 0f;
            const float maxSimSeconds = 12f;
            while (!bot.HasCompletedWaypoints && simElapsed < maxSimSeconds)
            {
                simElapsed += Time.deltaTime;
                yield return null;
            }

            var summary = _telemetry.EndRun(survived: true);
            _monitor.Detach();

            string violationSummary = _monitor.HasViolations
                ? $"{_monitor.Violations[0].category}: {_monitor.Violations[0].message}"
                : "none";

            Debug.Log($"[LIVE STRESS] Scene=Env_Gen_Arena_Demo | ReachedExit={bot.HasCompletedWaypoints} | SimTime={simElapsed:F2}s | Dist={summary.distanceTraveled:F1}m | Stuck={summary.stuckSeconds:F2}s | Violations={_monitor.Violations.Count} ({violationSummary}) | Errors={_monitor.ErrorLogCount}");

            Assert.IsTrue(bot.HasCompletedWaypoints,
                $"TraversalBot failed to reach ExitPoint within {maxSimSeconds}s (pos={player.transform.position}, exit={zone.ExitPoint.position}).");
            Assert.IsFalse(_monitor.HasViolations, $"Unexpected watchdog violations: {violationSummary}");
            Assert.AreEqual(0, _monitor.ErrorLogCount, $"Unexpected Unity error logs: {_monitor.ErrorLogCount}");
#endif
        }

        private (PlayerController player, BotInputSource bot) CreateTestPlayer(Vector3 position)
        {
            var statsSO = ScriptableObject.CreateInstance<PlayerStatsSO>();
            statsSO.moveSpeed = 12f;
            statsSO.acceleration = 80f;
            statsSO.deceleration = 60f;
            statsSO.rotationSpeed = 25f;
            statsSO.gravity = 20f;
            statsSO.wallRepulsionForce = 0f;
            statsSO.dashDistance = 6f;
            statsSO.dashDuration = 0.15f;
            statsSO.dashCooldown = 0.25f;
            statsSO.maxGrit = 3;
            statsSO.maxFocus = 100f;
            _cleanup.Add(statsSO);

            var go = new GameObject("TestPlayer");
            go.SetActive(false);
            go.transform.position = position;
            go.tag = GameConstants.TAG_PLAYER;
            go.layer = GameConstants.LAYER_PLAYER >= 0 ? GameConstants.LAYER_PLAYER : 0;
            _cleanup.Add(go);

            var cap = go.AddComponent<CapsuleCollider>();
            cap.radius = 0.5f;
            cap.height = 2f;
            cap.center = new Vector3(0f, 1f, 0f);

            go.AddComponent<KinematicMover>();
            var stats = go.AddComponent<PlayerStats>();
            stats.baseStats = statsSO;

            go.AddComponent<PlayerEnergy>();
            go.AddComponent<PlayerLoadout>();
            go.AddComponent<PlayerMotor>();
            go.AddComponent<PlayerDodge>();
            go.AddComponent<TargetScanner>();
            go.AddComponent<PlayerHealth>();
            go.AddComponent<PlayerExecution>();
            go.AddComponent<PlayerWeaponController>();

            var bot = go.AddComponent<BotInputSource>();
            go.AddComponent<PlayerInputHandler>();
            var player = go.AddComponent<PlayerController>();

            go.SetActive(true);
            return (player, bot);
        }
    }
}

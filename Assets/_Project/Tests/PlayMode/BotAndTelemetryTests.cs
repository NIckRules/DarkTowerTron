using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using DarkTowerTron.Core;
using DarkTowerTron.Core.Data;
using DarkTowerTron.Core.Input;
using DarkTowerTron.Core.Physics;
using DarkTowerTron.Core.Services;
using DarkTowerTron.Gameplay.Combat;
using DarkTowerTron.Gameplay.Player;
using DarkTowerTron.Gameplay.Player.Bot;
using DarkTowerTron.Systems.Telemetry;
using DarkTowerTron.Systems.TimeManagement;

namespace DarkTowerTron.Tests.PlayMode
{
    public class BotAndTelemetryTests
    {
        private class ConstantMoveInput : MonoBehaviour, IPlayerInput
        {
            public string ControllerId => "ConstantStub";
            public Vector2 MoveInput { get; set; }
            public Vector3 LookDirection { get; set; } = Vector3.forward;
            public bool FirePrimary => false;
            public bool FireSecondary => false;

            public event Action OnDash;
            public event Action OnGloryKill;

            public void ToggleInput(bool state) { }
            public void TriggerDash() => OnDash?.Invoke();
            public void TriggerGloryKill() => OnGloryKill?.Invoke();
        }

        private readonly List<UnityEngine.Object> _cleanup = new List<UnityEngine.Object>();
        private readonly List<string> _tempFiles = new List<string>();
        private SimulationMonitor _monitor;
        private RunTelemetryLogger _telemetry;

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
                if (_cleanup[i] != null) UnityEngine.Object.DestroyImmediate(_cleanup[i]);
            }
            _cleanup.Clear();

            for (int i = 0; i < _tempFiles.Count; i++)
            {
                if (!string.IsNullOrEmpty(_tempFiles[i]) && File.Exists(_tempFiles[i]))
                {
                    File.Delete(_tempFiles[i]);
                }
            }
            _tempFiles.Clear();
        }

        private string GetTempTelemetryPath(string name)
        {
            string dir = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "TestTelemetry");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, $"{name}_{Guid.NewGuid():N}.jsonl");
            _tempFiles.Add(path);
            return path;
        }

        private void BuildArena(bool includeCenterPillar)
        {
            var arena = new GameObject("TestArena");
            _cleanup.Add(arena);

            // Floor (24x24, top surface at y = 0)
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(arena.transform);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(24f, 1f, 24f);
            floor.layer = GameConstants.LAYER_GROUND >= 0 ? GameConstants.LAYER_GROUND : 0;

            int wallLayer = GameConstants.LAYER_WALL >= 0 ? GameConstants.LAYER_WALL : 0;

            // Perimeter walls
            CreateWall(arena.transform, "Wall_N", new Vector3(0f, 1.5f, 12f), new Vector3(24f, 3f, 1f), wallLayer);
            CreateWall(arena.transform, "Wall_S", new Vector3(0f, 1.5f, -12f), new Vector3(24f, 3f, 1f), wallLayer);
            CreateWall(arena.transform, "Wall_E", new Vector3(12f, 1.5f, 0f), new Vector3(1f, 3f, 24f), wallLayer);
            CreateWall(arena.transform, "Wall_W", new Vector3(-12f, 1.5f, 0f), new Vector3(1f, 3f, 24f), wallLayer);

            if (includeCenterPillar)
            {
                CreateWall(arena.transform, "CenterPillar", new Vector3(0f, 1.5f, 0f), new Vector3(3f, 3f, 3f), wallLayer);
            }
        }

        private static void CreateWall(Transform parent, string name, Vector3 pos, Vector3 scale, int layer)
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = name;
            wall.transform.SetParent(parent);
            wall.transform.position = pos;
            wall.transform.localScale = scale;
            wall.layer = layer;
        }

        private (PlayerController player, BotInputSource bot) CreateTestPlayer(Vector3 position, float wallRepulsion = 0f)
        {
            var statsSO = ScriptableObject.CreateInstance<PlayerStatsSO>();
            statsSO.moveSpeed = 12f;
            statsSO.acceleration = 80f;
            statsSO.deceleration = 60f;
            statsSO.rotationSpeed = 25f;
            statsSO.gravity = 20f;
            statsSO.wallRepulsionForce = wallRepulsion;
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

            // Attach BotInputSource before activating so PlayerInputHandler yields silently
            var bot = go.AddComponent<BotInputSource>();
            go.AddComponent<PlayerInputHandler>();
            var player = go.AddComponent<PlayerController>();

            go.SetActive(true);
            return (player, bot);
        }

        private (RunTelemetryLogger telemetry, SimulationMonitor monitor) CreateMonitoringRig()
        {
            var rigGo = new GameObject("TestMonitoringRig");
            _cleanup.Add(rigGo);

            _telemetry = rigGo.AddComponent<RunTelemetryLogger>();
            _telemetry.sampleIntervalSeconds = 0.1f;
            _telemetry.writeToDisk = true;

            _monitor = rigGo.AddComponent<SimulationMonitor>();
            _monitor.failOnLogErrors = true;
            _monitor.captureSnapshotsOnViolation = false;

            return (_telemetry, _monitor);
        }

        [UnityTest]
        public IEnumerator TraversalBot_NavigatesAroundObstacleToGoal_WithZeroWatchdogViolations()
        {
            BuildArena(includeCenterPillar: true);
            var (player, bot) = CreateTestPlayer(new Vector3(-6f, 0.05f, -6f));
            var (telemetry, monitor) = CreateMonitoringRig();

            var route = new List<Vector3>
            {
                new Vector3(-2f, 0f, -6f),
                new Vector3(6f, 0f, -2f),
                new Vector3(6f, 0f, 6f)
            };
            bot.Configure(BotPersonaConfig.CreateTraversal(101), route);

            string outPath = GetTempTelemetryPath("traversal");
            telemetry.BeginRun(player, seed: 101, customOutputPath: outPath);
            monitor.Attach(player, telemetry);

            if (ServiceLocator.TryGet<ITimeService>(out var timeService))
                timeService.SetTimeScale(4f);
            else
                Time.timeScale = 4f;

            float simElapsed = 0f;
            while (!bot.HasCompletedWaypoints && simElapsed < 10f)
            {
                simElapsed += Time.deltaTime;
                yield return null;
            }

            var summary = telemetry.EndRun(survived: true);
            monitor.Detach();

            Assert.IsTrue(bot.HasCompletedWaypoints, $"TraversalBot failed to reach goal within 10s (idx={bot.CurrentWaypointIndex}, pos={player.transform.position}).");
            Assert.IsFalse(monitor.HasViolations, $"Unexpected watchdog violations: {(monitor.HasViolations ? monitor.Violations[0].category + ": " + monitor.Violations[0].message : "")}");
            Assert.Greater(summary.distanceTraveled, 12f);
            Assert.IsTrue(summary.survived);
            Assert.IsTrue(File.Exists(outPath));

            string content = File.ReadAllText(outPath);
            StringAssert.Contains("\"type\":\"header\"", content);
            StringAssert.Contains("\"type\":\"sample\"", content);
            StringAssert.Contains("\"type\":\"summary\"", content);
        }

        [UnityTest]
        public IEnumerator SimulationMonitor_DetectsStuckViolation_WhenPushingAgainstSolidWall()
        {
            BuildArena(includeCenterPillar: false);
            var (player, _) = CreateTestPlayer(new Vector3(0f, 0.05f, 10.9f), wallRepulsion: 0f);
            var stub = player.gameObject.AddComponent<ConstantMoveInput>();
            stub.MoveInput = new Vector2(0f, 1f);
            player.SetInputSource(stub);

            var (telemetry, monitor) = CreateMonitoringRig();
            monitor.stuckDistanceThreshold = 0.4f;
            monitor.stuckTimeThreshold = 0.4f;

            telemetry.BeginRun(player, controllerIdOverride: "Stub_WallPush", seed: 1, customOutputPath: GetTempTelemetryPath("stuck"));
            monitor.Attach(player, telemetry);

            float simElapsed = 0f;
            while (!monitor.HasViolations && simElapsed < 2.0f)
            {
                simElapsed += Time.deltaTime;
                yield return null;
            }

            var summary = telemetry.EndRun(survived: true);
            monitor.Detach();

            Assert.IsTrue(monitor.HasViolations, "Expected SimulationMonitor to flag a Stuck violation.");
            Assert.AreEqual("Stuck", monitor.Violations[0].category);
            Assert.Greater(monitor.TotalStuckSeconds, 0f);
            Assert.Greater(summary.watchdogViolations, 0);
        }

        [UnityTest]
        public IEnumerator StaggerHunterBot_EngagesEnemiesAtHighTimeScale_WithZeroErrorsOrNaN()
        {
            BuildArena(includeCenterPillar: false);
            var (player, bot) = CreateTestPlayer(new Vector3(-5f, 0.05f, 0f));
            var (telemetry, monitor) = CreateMonitoringRig();

            // Create two stationary test enemies on Enemy layer
            for (int i = 0; i < 2; i++)
            {
                var enemy = new GameObject($"TestEnemy_{i}");
                enemy.transform.position = new Vector3(4f, 0.5f, (i == 0 ? -3f : 3f));
                enemy.layer = GameConstants.LAYER_ENEMY >= 0 ? GameConstants.LAYER_ENEMY : 0;
                enemy.tag = GameConstants.TAG_ENEMY;
                enemy.AddComponent<BoxCollider>();
                var receiver = enemy.AddComponent<DamageReceiver>();
                receiver.useOverrides = true;
                _cleanup.Add(enemy);
            }

            bot.Configure(BotPersonaConfig.CreateStaggerHunter(303));
            telemetry.BeginRun(player, seed: 303, customOutputPath: GetTempTelemetryPath("stagger_hunter"));
            monitor.Attach(player, telemetry);

            if (ServiceLocator.TryGet<ITimeService>(out var timeService))
                timeService.SetTimeScale(4f);
            else
                Time.timeScale = 4f;

            float simElapsed = 0f;
            while (simElapsed < 2.0f)
            {
                simElapsed += Time.deltaTime;
                yield return null;
            }

            var summary = telemetry.EndRun(survived: true);
            monitor.Detach();

            Assert.IsFalse(monitor.HasViolations, $"Unexpected watchdog violation: {(monitor.HasViolations ? monitor.Violations[0].category + ": " + monitor.Violations[0].message : "")}");
            Assert.AreEqual(0, monitor.ErrorLogCount);
            Assert.AreEqual("Bot_StaggerHunter", summary.controllerId);
            Assert.Greater(summary.distanceTraveled, 1f);
        }

        [UnityTest]
        public IEnumerator RunTelemetryLogger_ProducesIdenticalSchema_ForHumanAndBotRuns()
        {
            BuildArena(includeCenterPillar: false);
            var (player, _) = CreateTestPlayer(new Vector3(0f, 0.05f, 0f));
            var (telemetry, _) = CreateMonitoringRig();

            string humanPath = GetTempTelemetryPath("human_schema");
            string botPath = GetTempTelemetryPath("bot_schema");

            telemetry.BeginRun(player, controllerIdOverride: "Human", seed: 42, customOutputPath: humanPath);
            yield return null;
            telemetry.RecordEnemyKilled(wasStaggered: true);
            var humanSummary = telemetry.EndRun(survived: true);

            telemetry.BeginRun(player, controllerIdOverride: "Bot_Kiter", seed: 42, customOutputPath: botPath);
            yield return null;
            telemetry.RecordEnemyKilled(wasStaggered: true);
            var botSummary = telemetry.EndRun(survived: true);

            Assert.AreEqual("Human", humanSummary.controllerId);
            Assert.AreEqual("Bot_Kiter", botSummary.controllerId);
            Assert.AreEqual(1, humanSummary.totalKills);
            Assert.AreEqual(1, botSummary.totalKills);
            Assert.AreEqual(1, humanSummary.staggeredKills);
            Assert.AreEqual(1, botSummary.staggeredKills);
            Assert.AreEqual(1f, humanSummary.staggerKillRatio, 1e-4f);
            Assert.AreEqual(1f, botSummary.staggerKillRatio, 1e-4f);

            string humanJson = File.ReadAllText(humanPath);
            string botJson = File.ReadAllText(botPath);
            string[] requiredKeys =
            {
                "\"controllerId\"",
                "\"staggerKillRatio\"",
                "\"avgFocus\"",
                "\"distanceTraveled\"",
                "\"stuckSeconds\"",
                "\"watchdogViolations\""
            };

            foreach (string key in requiredKeys)
            {
                StringAssert.Contains(key, humanJson);
                StringAssert.Contains(key, botJson);
            }
        }
    }
}

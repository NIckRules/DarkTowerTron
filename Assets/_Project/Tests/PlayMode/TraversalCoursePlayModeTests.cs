using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using DarkTowerTron.Core.Events;
using DarkTowerTron.Core.Services;
using DarkTowerTron.Gameplay.Environment;
using DarkTowerTron.Gameplay.Player;
using DarkTowerTron.Gameplay.Player.Bot;
using DarkTowerTron.Systems.GameModes;
using DarkTowerTron.Systems.Telemetry;
using DarkTowerTron.Systems.TimeManagement;

namespace DarkTowerTron.Tests.PlayMode
{
    public class TraversalCoursePlayModeTests
    {
        private GameObject _rigGo;
        private RunTelemetryLogger _telemetry;
        private SimulationMonitor _monitor;
        private BotInputSource _bot;
        private VoidEventChannelSO _victoryEvent;
        private bool _victoryReached;

        private void OnVictory() => _victoryReached = true;

        [TearDown]
        public void TearDown()
        {
            if (_victoryEvent != null)
            {
                _victoryEvent.OnEventRaised -= OnVictory;
                _victoryEvent = null;
            }
            _victoryReached = false;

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

            if (_rigGo != null)
            {
                Object.DestroyImmediate(_rigGo);
                _rigGo = null;
            }

            _bot = null;
        }

        [UnityTearDown]
        public IEnumerator UnityTearDown()
        {
            string[] scenes = { "Arena_Traversal_01", "Arena_Traversal_02" };
            foreach (string sceneName in scenes)
            {
                var loaded = SceneManager.GetSceneByName(sceneName);
                if (loaded.IsValid() && loaded.isLoaded)
                {
                    var empty = SceneManager.CreateScene($"TraversalCleanup_{System.Guid.NewGuid():N}");
                    SceneManager.SetActiveScene(empty);
                    yield return SceneManager.UnloadSceneAsync(loaded);
                }
            }
        }

        [UnityTest]
        public IEnumerator TraversalCourse_LevelRunnerBot_DashesGapsAndReachesExit()
        {
            _victoryReached = false;

            var loadOp = SceneManager.LoadSceneAsync("Arena_Traversal_01", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "Failed to initiate LoadSceneAsync for 'Arena_Traversal_01'.");
            yield return loadOp;

            yield return null;
            yield return null;

            var voidChannels = Resources.FindObjectsOfTypeAll<VoidEventChannelSO>();
            for (int i = 0; i < voidChannels.Length; i++)
            {
                if (voidChannels[i] != null && voidChannels[i].name == "Event_Game_Victory")
                {
                    _victoryEvent = voidChannels[i];
                    _victoryEvent.OnEventRaised += OnVictory;
                    break;
                }
            }

            var session = Object.FindObjectOfType<GameSession>();
            Assert.IsNotNull(session, "GameSession not found in Arena_Traversal_01.");

            var player = PlayerController.Instance;
            Assert.IsNotNull(player, "PlayerController.Instance not found in Arena_Traversal_01.");

            var zone = Object.FindObjectOfType<Zone>();
            Assert.IsNotNull(zone, "Zone not found in Arena_Traversal_01.");
            Assert.IsNotNull(zone.ExitPoint, "Zone.ExitPoint not assigned in Arena_Traversal_01.");

            // Route through the West dash gap, then the North-center dash gap, into the Exit pad
            var route = new List<Vector3>
            {
                new Vector3(-10f, 0f, -10f),
                new Vector3(-10f, 0f, 0f),
                new Vector3(0f, 0f, 5f),
                new Vector3(0f, 0f, 15f),
                zone.ExitPoint.position
            };

            _bot = player.gameObject.GetComponent<BotInputSource>();
            if (_bot == null) _bot = player.gameObject.AddComponent<BotInputSource>();
            _bot.Configure(BotPersonaConfig.CreateLevelRunner(808), route);
            player.SetInputSource(_bot);

            session.BeginGame();
            yield return null;

            _rigGo = new GameObject("TraversalStressRig");
            _telemetry = _rigGo.AddComponent<RunTelemetryLogger>();
            _telemetry.sampleIntervalSeconds = 0.2f;
            _telemetry.writeToDisk = true;
            _telemetry.autoBindLoadedEventChannels = true;

            _monitor = _rigGo.AddComponent<SimulationMonitor>();
            _monitor.stuckTimeThreshold = 3.0f;
            _monitor.minValidY = -30f;
            _monitor.captureSnapshotsOnViolation = true;
            _monitor.failOnLogErrors = true;

            _telemetry.BeginRun(player, seed: 808);
            _monitor.Attach(player, _telemetry);

            string snapStart = _monitor.CaptureSnapshot("traversal_start");

            if (ServiceLocator.TryGet<ITimeService>(out var timeService))
                timeService.SetTimeScale(3f);
            else
                Time.timeScale = 3f;

            var playerHealth = player.GetComponent<PlayerHealth>();
            float simElapsed = 0f;
            bool tookMidSnap = false;
            string snapMid = null;
            const float maxSimSeconds = 30f;

            while (simElapsed < maxSimSeconds)
            {
                simElapsed += Time.deltaTime;

                if (!tookMidSnap && simElapsed >= 4f)
                {
                    tookMidSnap = true;
                    snapMid = _monitor.CaptureSnapshot("traversal_mid");
                }

                if (playerHealth != null && playerHealth.IsDead) break;
                if (_victoryReached) break;

                yield return null;
            }

            string snapEnd = _monitor.CaptureSnapshot("traversal_end");

            bool survived = playerHealth == null || !playerHealth.IsDead;
            var summary = _telemetry.EndRun(survived);
            _monitor.Detach();

            string violationSummary = _monitor.HasViolations
                ? $"{_monitor.Violations[0].category}: {_monitor.Violations[0].message}"
                : "none";

            TestContext.Out.WriteLine($"[LIVE STRESS] Scene=Arena_Traversal_01 | Controller={summary.controllerId} | Survived={survived} | Victory={_victoryReached} | SimTime={simElapsed:F2}s | Dist={summary.distanceTraveled:F1}m | Waypoints={_bot.CurrentWaypointIndex}/{route.Count} | Dashes={summary.dashesUsed} | HitsTaken={summary.hitsTaken} | AvgFocus={summary.avgFocus:F1} | Stuck={summary.stuckSeconds:F2}s | Violations={_monitor.Violations.Count} ({violationSummary}) | Errors={_monitor.ErrorLogCount}");
            TestContext.Out.WriteLine($"[LIVE STRESS] Telemetry={_telemetry.LastOutputPath}");
            TestContext.Out.WriteLine($"[LIVE STRESS] Snapshots=start:{(string.IsNullOrEmpty(snapStart) ? "skipped" : Path.GetFileName(snapStart))}, mid:{(string.IsNullOrEmpty(snapMid) ? "skipped" : Path.GetFileName(snapMid))}, end:{(string.IsNullOrEmpty(snapEnd) ? "skipped" : Path.GetFileName(snapEnd))}");

            Assert.IsFalse(_monitor.HasViolations, $"Watchdog violation(s) in Arena_Traversal_01: {violationSummary}");
            Assert.AreEqual(0, _monitor.ErrorLogCount, $"Unexpected Unity error log(s) in Arena_Traversal_01: {_monitor.ErrorLogCount}");
            Assert.IsTrue(_victoryReached, $"Bot failed to reach ExitPoint in Arena_Traversal_01 (wp={_bot.CurrentWaypointIndex}/{route.Count}, pos={player.transform.position}).");
            Assert.GreaterOrEqual(summary.dashesUsed, 2, $"Expected bot to use at least 2 dashes across gaps (got {summary.dashesUsed}).");
        }

        [UnityTest]
        public IEnumerator TraversalCourse02_SCurve_LevelRunnerBot_ExecutesAnchorZipAndAirDash()
        {
            _victoryReached = false;

            var loadOp = SceneManager.LoadSceneAsync("Arena_Traversal_02", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "Failed to initiate LoadSceneAsync for 'Arena_Traversal_02'.");
            yield return loadOp;

            yield return null;
            yield return null;

            var voidChannels = Resources.FindObjectsOfTypeAll<VoidEventChannelSO>();
            for (int i = 0; i < voidChannels.Length; i++)
            {
                if (voidChannels[i] != null && voidChannels[i].name == "Event_Game_Victory")
                {
                    _victoryEvent = voidChannels[i];
                    _victoryEvent.OnEventRaised += OnVictory;
                    break;
                }
            }

            var session = Object.FindObjectOfType<GameSession>();
            Assert.IsNotNull(session, "GameSession not found in Arena_Traversal_02.");

            var player = PlayerController.Instance;
            Assert.IsNotNull(player, "PlayerController.Instance not found in Arena_Traversal_02.");

            var zone = Object.FindObjectOfType<Zone>();
            Assert.IsNotNull(zone, "Zone not found in Arena_Traversal_02.");
            Assert.IsNotNull(zone.ExitPoint, "Zone.ExitPoint not assigned in Arena_Traversal_02.");

            var route = new List<Vector3>
            {
                new Vector3(-15f, 0f, -10f),  // Approach North Gap 1
                new Vector3(-15f, 0f, 5f),    // Land on West bend & turn East
                new Vector3(-10f, 0f, 5f),    // Align with Aerial Anchor center row
                new Vector3(15f, 0f, 5f),     // Cross 10m Anchor chasm (Shoot -> Glory Kill -> Air Dash) to East bend
                new Vector3(15f, 0f, 20f),    // Turn North & dash Gap 3
                zone.ExitPoint.position       // Reach Exit
            };

            _bot = player.gameObject.GetComponent<BotInputSource>();
            if (_bot == null) _bot = player.gameObject.AddComponent<BotInputSource>();
            _bot.Configure(BotPersonaConfig.CreateLevelRunner(909), route);
            player.SetInputSource(_bot);

            session.BeginGame();
            yield return null;

            _rigGo = new GameObject("Traversal02StressRig");
            _telemetry = _rigGo.AddComponent<RunTelemetryLogger>();
            _telemetry.sampleIntervalSeconds = 0.2f;
            _telemetry.writeToDisk = true;
            _telemetry.autoBindLoadedEventChannels = true;

            _monitor = _rigGo.AddComponent<SimulationMonitor>();
            _monitor.stuckTimeThreshold = 3.5f;
            _monitor.minValidY = -30f;
            _monitor.captureSnapshotsOnViolation = true;
            _monitor.failOnLogErrors = true;

            _telemetry.BeginRun(player, seed: 909);
            _monitor.Attach(player, _telemetry);

            string snapStart = _monitor.CaptureSnapshot("traversal02_start");

            if (ServiceLocator.TryGet<ITimeService>(out var timeService))
                timeService.SetTimeScale(3f);
            else
                Time.timeScale = 3f;

            var playerHealth = player.GetComponent<PlayerHealth>();
            float simElapsed = 0f;
            bool tookMidSnap = false;
            string snapMid = null;
            const float maxSimSeconds = 35f;

            while (simElapsed < maxSimSeconds)
            {
                simElapsed += Time.deltaTime;

                if (!tookMidSnap && (player.transform.position.x > -11f || simElapsed >= 4f))
                {
                    tookMidSnap = true;
                    snapMid = _monitor.CaptureSnapshot("traversal02_mid");
                }

                if (playerHealth != null && playerHealth.IsDead) break;
                if (_victoryReached) break;

                yield return null;
            }

            string snapEnd = _monitor.CaptureSnapshot("traversal02_end");

            bool survived = playerHealth == null || !playerHealth.IsDead;
            var summary = _telemetry.EndRun(survived);
            _monitor.Detach();

            string violationSummary = _monitor.HasViolations
                ? $"{_monitor.Violations[0].category}: {_monitor.Violations[0].message}"
                : "none";

            TestContext.Out.WriteLine($"[LIVE STRESS] Scene=Arena_Traversal_02 | Controller={summary.controllerId} | Survived={survived} | Victory={_victoryReached} | SimTime={simElapsed:F2}s | Dist={summary.distanceTraveled:F1}m | Waypoints={_bot.CurrentWaypointIndex}/{route.Count} | Dashes={summary.dashesUsed} | GloryKills={summary.gloryKillsUsed} | HitsTaken={summary.hitsTaken} | AvgFocus={summary.avgFocus:F1} | Stuck={summary.stuckSeconds:F2}s | Violations={_monitor.Violations.Count} ({violationSummary}) | Errors={_monitor.ErrorLogCount}");
            TestContext.Out.WriteLine($"[LIVE STRESS] Telemetry={_telemetry.LastOutputPath}");
            TestContext.Out.WriteLine($"[LIVE STRESS] Snapshots=start:{(string.IsNullOrEmpty(snapStart) ? "skipped" : Path.GetFileName(snapStart))}, mid:{(string.IsNullOrEmpty(snapMid) ? "skipped" : Path.GetFileName(snapMid))}, end:{(string.IsNullOrEmpty(snapEnd) ? "skipped" : Path.GetFileName(snapEnd))}");

            Assert.IsFalse(_monitor.HasViolations, $"Watchdog violation(s) in Arena_Traversal_02: {violationSummary}");
            Assert.AreEqual(0, _monitor.ErrorLogCount, $"Unexpected Unity error log(s) in Arena_Traversal_02: {_monitor.ErrorLogCount}");
            Assert.IsTrue(_victoryReached, $"Bot failed to reach ExitPoint in Arena_Traversal_02 (wp={_bot.CurrentWaypointIndex}/{route.Count}, pos={player.transform.position}).");
            Assert.GreaterOrEqual(summary.gloryKillsUsed, 1, $"Expected bot to execute at least 1 Anchor Glory Kill across wide chasm (got {summary.gloryKillsUsed}).");
            Assert.GreaterOrEqual(summary.dashesUsed, 3, $"Expected bot to use at least 3 dashes (Gap 1 + post-Anchor Air Dash + Gap 3; got {summary.dashesUsed}).");
        }
    }
}

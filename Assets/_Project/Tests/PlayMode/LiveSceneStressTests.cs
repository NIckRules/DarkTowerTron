using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using DarkTowerTron.Core.Services;
using DarkTowerTron.Gameplay.Enemies;
using DarkTowerTron.Gameplay.Player;
using DarkTowerTron.Gameplay.Player.Bot;
using DarkTowerTron.Systems.GameModes;
using DarkTowerTron.Systems.Telemetry;
using DarkTowerTron.Systems.TimeManagement;
using DarkTowerTron.Systems.Waves;

namespace DarkTowerTron.Tests.PlayMode
{
    public class LiveSceneStressTests
    {
        private GameObject _rigGo;
        private RunTelemetryLogger _telemetry;
        private SimulationMonitor _monitor;
        private BotInputSource _bot;

        [TearDown]
        public void TearDown()
        {
            if (ServiceLocator.TryGet<ITimeService>(out var timeService))
                timeService.SetTimeScale(1f);
            else
                Time.timeScale = 1f;

            if (ServiceLocator.TryGet<IWaveService>(out var waveService))
                waveService.CancelWave();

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

        [UnityTest]
        public IEnumerator IntroScene_LevelRunnerBot_StressRun_ProducesTelemetryAndZeroCriticalViolations()
        {
            var loadOp = SceneManager.LoadSceneAsync("0_Intro", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "Failed to initiate LoadSceneAsync for '0_Intro'.");
            yield return loadOp;

            // Allow GameSession.Start(), Zone, and PlayerStart registration to finish
            yield return null;
            yield return null;

            var session = Object.FindObjectOfType<GameSession>();
            Assert.IsNotNull(session, "GameSession not found in 0_Intro.");
            session.BeginGame();
            yield return null;

            var player = PlayerController.Instance;
            Assert.IsNotNull(player, "PlayerController.Instance not found in 0_Intro.");

            var playerHealth = player.GetComponent<PlayerHealth>();

            var route = LevelRouteBuilder.BuildRoute(player.transform.position);
            Assert.IsNotEmpty(route, "LevelRouteBuilder found no route waypoints in 0_Intro.");

            _bot = player.gameObject.GetComponent<BotInputSource>();
            if (_bot == null) _bot = player.gameObject.AddComponent<BotInputSource>();
            _bot.Configure(BotPersonaConfig.CreateLevelRunner(505), route);
            player.SetInputSource(_bot);

            _rigGo = new GameObject("LiveStressRig");
            _telemetry = _rigGo.AddComponent<RunTelemetryLogger>();
            _telemetry.sampleIntervalSeconds = 0.2f;
            _telemetry.writeToDisk = true;

            _monitor = _rigGo.AddComponent<SimulationMonitor>();
            _monitor.stuckTimeThreshold = 3.0f;
            _monitor.captureSnapshotsOnViolation = true;
            _monitor.failOnLogErrors = true;

            _telemetry.BeginRun(player, seed: 505);
            _monitor.Attach(player, _telemetry);

            string snapStart = _monitor.CaptureSnapshot("0_Intro_start");

            if (ServiceLocator.TryGet<ITimeService>(out var timeService))
                timeService.SetTimeScale(3f);
            else
                Time.timeScale = 3f;

            float simElapsed = 0f;
            bool tookMidSnap = false;
            string snapMid = null;
            const float maxSimSeconds = 20f;

            while (simElapsed < maxSimSeconds)
            {
                simElapsed += Time.deltaTime;

                if (!tookMidSnap && simElapsed >= 6f)
                {
                    tookMidSnap = true;
                    snapMid = _monitor.CaptureSnapshot("0_Intro_mid");
                }

                if (playerHealth != null && playerHealth.IsDead) break;
                if (Time.timeScale < 1f) break; // GameSession triggered victory or game over
                if (_bot.HasCompletedWaypoints && Object.FindObjectsOfType<EnemyController>().Length == 0) break;

                yield return null;
            }

            string snapEnd = _monitor.CaptureSnapshot("0_Intro_end");

            bool survived = playerHealth == null || !playerHealth.IsDead;
            var summary = _telemetry.EndRun(survived);
            _monitor.Detach();

            string violationDetail = _monitor.HasViolations
                ? $"{_monitor.Violations[0].category}: {_monitor.Violations[0].message}"
                : "none";

            TestContext.Out.WriteLine(
                $"[LIVE STRESS] Scene=0_Intro | Controller={summary.controllerId} | Survived={summary.survived} | " +
                $"SimTime={summary.durationSeconds:F2}s | Dist={summary.distanceTraveled:F1}m | " +
                $"Waypoints={_bot.CurrentWaypointIndex}/{route.Count} | Kills={summary.totalKills} | " +
                $"AvgFocus={summary.avgFocus:F1} | Stuck={summary.stuckSeconds:F2}s | " +
                $"Violations={summary.watchdogViolations} ({violationDetail}) | Errors={_monitor.ErrorLogCount}");
            TestContext.Out.WriteLine($"[LIVE STRESS] Telemetry={_telemetry.LastOutputPath}");
            TestContext.Out.WriteLine($"[LIVE STRESS] Snapshots=start:{snapStart ?? "skipped"}, mid:{snapMid ?? "skipped"}, end:{snapEnd ?? "skipped"}");

            Assert.AreEqual(0, _monitor.ErrorLogCount, $"0_Intro emitted {_monitor.ErrorLogCount} runtime error(s). First violation: {violationDetail}");

            foreach (var v in _monitor.Violations)
            {
                Assert.AreNotEqual("NaN", v.category, $"NaN detected in 0_Intro: {v.message}");
                Assert.AreNotEqual("VoidFall", v.category, $"VoidFall detected in 0_Intro: {v.message}");
            }

            Assert.Greater(summary.distanceTraveled, 5f, "LevelRunner bot failed to move meaningfully inside 0_Intro.");
            Assert.IsTrue(File.Exists(_telemetry.LastOutputPath), "Telemetry JSONL file was not written.");
        }
    }
}

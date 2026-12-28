using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using DarkTowerTron.Core.Events;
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
            _victoryReached = false;

            var loadOp = SceneManager.LoadSceneAsync("0_Intro", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "Failed to initiate LoadSceneAsync for '0_Intro'.");
            yield return loadOp;

            // Allow GameSession.Start(), Zone, and PlayerStart registration to finish
            yield return null;
            yield return null;

            // Subscribe to Event_Game_Victory (avoids mistaking HitStop timeScale drops for Victory/GameOver)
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
            _telemetry.autoBindLoadedEventChannels = true;

            _monitor = _rigGo.AddComponent<SimulationMonitor>();
            _monitor.stuckTimeThreshold = 3.0f;
            _monitor.minValidY = -30f; // Below Prop_Trigger_Void (~y=-20) so VoidKiller respawns aren't flagged as falling out of world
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
            const float maxSimSeconds = 35f;

            while (simElapsed < maxSimSeconds)
            {
                simElapsed += Time.deltaTime;

                if (!tookMidSnap && simElapsed >= 10f)
                {
                    tookMidSnap = true;
                    snapMid = _monitor.CaptureSnapshot("0_Intro_mid");
                }

                if (playerHealth != null && playerHealth.IsDead) break;
                if (_victoryReached) break;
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
                $"Victory={_victoryReached} | SimTime={summary.durationSeconds:F2}s | Dist={summary.distanceTraveled:F1}m | " +
                $"Waypoints={_bot.CurrentWaypointIndex}/{route.Count} | Kills={summary.totalKills} (Stagger={summary.staggeredKills}) | " +
                $"Dashes={summary.dashesUsed} | GloryKills={summary.gloryKillsUsed} | HitsTaken={summary.hitsTaken} | " +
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

            Assert.Greater(summary.distanceTraveled, 25f, "LevelRunner bot failed to progress across 0_Intro.");
            Assert.GreaterOrEqual(summary.totalKills, 1, "Bot should score at least 1 enemy kill in 0_Intro.");
            Assert.GreaterOrEqual(summary.dashesUsed + summary.gloryKillsUsed, 1, "Bot should use at least one Dash or Glory Kill.");
            Assert.IsTrue(File.Exists(_telemetry.LastOutputPath), "Telemetry JSONL file was not written.");
        }
    }
}

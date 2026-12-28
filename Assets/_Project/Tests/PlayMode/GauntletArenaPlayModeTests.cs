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
using DarkTowerTron.Systems.Waves;

namespace DarkTowerTron.Tests.PlayMode
{
    public class GauntletArenaPlayModeTests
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

        [UnityTearDown]
        public IEnumerator UnityTearDown()
        {
            var loaded = SceneManager.GetSceneByName("Arena_Gauntlet_01");
            if (loaded.IsValid() && loaded.isLoaded)
            {
                var empty = SceneManager.CreateScene($"GauntletCleanup_{System.Guid.NewGuid():N}");
                SceneManager.SetActiveScene(empty);
                yield return SceneManager.UnloadSceneAsync(loaded);
            }
        }

        [UnityTest]
        public IEnumerator GauntletArena_LevelRunnerBot_FightsMultiWave_ZeroViolations()
        {
            _victoryReached = false;

            var loadOp = SceneManager.LoadSceneAsync("Arena_Gauntlet_01", LoadSceneMode.Single);
            Assert.IsNotNull(loadOp, "Failed to initiate LoadSceneAsync for 'Arena_Gauntlet_01'.");
            yield return loadOp;

            // Allow GameSession.Start(), Zone, WaveService, and PlayerStart registration to finish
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
            Assert.IsNotNull(session, "GameSession not found in Arena_Gauntlet_01.");

            var player = PlayerController.Instance;
            Assert.IsNotNull(player, "PlayerController.Instance not found in Arena_Gauntlet_01.");

            var zone = Object.FindObjectOfType<Zone>();
            Assert.IsNotNull(zone, "Zone not found in Arena_Gauntlet_01.");
            Assert.IsNotNull(zone.ExitPoint, "Zone.ExitPoint not assigned in Arena_Gauntlet_01.");

            var route = new List<Vector3>
            {
                zone.transform.TransformPoint(zone.Bounds.center),
                zone.ExitPoint.position
            };

            // Attach BotInputSource BEFORE BeginGame() so GameSession does not start a duplicate Human telemetry run
            _bot = player.gameObject.GetComponent<BotInputSource>();
            if (_bot == null) _bot = player.gameObject.AddComponent<BotInputSource>();
            _bot.Configure(BotPersonaConfig.CreateLevelRunner(707), route);
            player.SetInputSource(_bot);

            session.BeginGame();
            yield return null;

            _rigGo = new GameObject("GauntletStressRig");
            _telemetry = _rigGo.AddComponent<RunTelemetryLogger>();
            _telemetry.sampleIntervalSeconds = 0.2f;
            _telemetry.writeToDisk = true;
            _telemetry.autoBindLoadedEventChannels = true;

            _monitor = _rigGo.AddComponent<SimulationMonitor>();
            _monitor.stuckTimeThreshold = 3.0f;
            _monitor.minValidY = -30f;
            _monitor.captureSnapshotsOnViolation = true;
            _monitor.failOnLogErrors = true;

            _telemetry.BeginRun(player, seed: 707);
            _monitor.Attach(player, _telemetry);

            string snapStart = _monitor.CaptureSnapshot("gauntlet_start");

            if (ServiceLocator.TryGet<ITimeService>(out var timeService))
                timeService.SetTimeScale(3f);
            else
                Time.timeScale = 3f;

            var playerHealth = player.GetComponent<PlayerHealth>();
            float simElapsed = 0f;
            bool tookMidSnap = false;
            string snapMid = null;
            const float maxSimSeconds = 90f;

            while (simElapsed < maxSimSeconds)
            {
                simElapsed += Time.deltaTime;

                if (!tookMidSnap && simElapsed >= 15f)
                {
                    tookMidSnap = true;
                    snapMid = _monitor.CaptureSnapshot("gauntlet_mid");
                }

                if (playerHealth != null && playerHealth.IsDead) break;
                if (_victoryReached) break;

                yield return null;
            }

            string snapEnd = _monitor.CaptureSnapshot("gauntlet_end");

            bool survived = playerHealth == null || !playerHealth.IsDead;
            var summary = _telemetry.EndRun(survived);
            _monitor.Detach();

            string violationSummary = _monitor.HasViolations
                ? $"{_monitor.Violations[0].category}: {_monitor.Violations[0].message}"
                : "none";

            TestContext.Out.WriteLine($"[LIVE STRESS] Scene=Arena_Gauntlet_01 | Controller={summary.controllerId} | Survived={survived} | Victory={_victoryReached} | SimTime={simElapsed:F2}s | Dist={summary.distanceTraveled:F1}m | Kills={summary.totalKills} (Stagger={summary.staggeredKills}) | Dashes={summary.dashesUsed} | GloryKills={summary.gloryKillsUsed} | HitsTaken={summary.hitsTaken} | AvgFocus={summary.avgFocus:F1} | Stuck={summary.stuckSeconds:F2}s | Violations={_monitor.Violations.Count} ({violationSummary}) | Errors={_monitor.ErrorLogCount}");
            TestContext.Out.WriteLine($"[LIVE STRESS] Telemetry={_telemetry.LastOutputPath}");
            TestContext.Out.WriteLine($"[LIVE STRESS] Snapshots=start:{(string.IsNullOrEmpty(snapStart) ? "skipped" : Path.GetFileName(snapStart))}, mid:{(string.IsNullOrEmpty(snapMid) ? "skipped" : Path.GetFileName(snapMid))}, end:{(string.IsNullOrEmpty(snapEnd) ? "skipped" : Path.GetFileName(snapEnd))}");

            Assert.IsFalse(_monitor.HasViolations, $"Watchdog violation(s) in Arena_Gauntlet_01: {violationSummary}");
            Assert.AreEqual(0, _monitor.ErrorLogCount, $"Unexpected Unity error log(s) in Arena_Gauntlet_01: {_monitor.ErrorLogCount}");
            Assert.GreaterOrEqual(summary.totalKills, 3, $"Expected bot to score at least 3 kills in Arena_Gauntlet_01 (got {summary.totalKills}).");
        }
    }
}

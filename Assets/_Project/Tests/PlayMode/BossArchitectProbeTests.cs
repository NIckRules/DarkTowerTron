using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using DarkTowerTron.Core;
using DarkTowerTron.Core.Data;
using DarkTowerTron.Core.Events;
using DarkTowerTron.Core.Physics;
using DarkTowerTron.Core.Services;
using DarkTowerTron.Gameplay.Combat;
using DarkTowerTron.Gameplay.Enemies;
using DarkTowerTron.Gameplay.Enemies.Bosses;
using DarkTowerTron.Gameplay.Player;
using DarkTowerTron.Gameplay.Player.Bot;
using DarkTowerTron.Systems.Telemetry;
using DarkTowerTron.Systems.TimeManagement;

namespace DarkTowerTron.Tests.PlayMode
{
    public class BossArchitectProbeTests
    {
        private readonly List<Object> _cleanup = new List<Object>();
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
                if (_cleanup[i] != null) Object.DestroyImmediate(_cleanup[i]);
            }
            _cleanup.Clear();

            for (int i = 0; i < _tempFiles.Count; i++)
            {
                if (!string.IsNullOrEmpty(_tempFiles[i]) && File.Exists(_tempFiles[i]))
                    File.Delete(_tempFiles[i]);
            }
            _tempFiles.Clear();
        }

        private string GetTempTelemetryPath(string name)
        {
            string dir = Path.Combine(Directory.GetCurrentDirectory(), "Logs", "TestTelemetry");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, $"{name}_{System.Guid.NewGuid():N}.jsonl");
            _tempFiles.Add(path);
            return path;
        }

        private GameObject CreateBossProjectileTemplate()
        {
            var go = new GameObject("TestBossProjectile");
            go.SetActive(false);
            go.layer = GameConstants.LAYER_PROJECTILE >= 0 ? GameConstants.LAYER_PROJECTILE : 0;
            go.tag = GameConstants.TAG_PROJECTILE;
            var col = go.AddComponent<SphereCollider>();
            col.isTrigger = true;
            col.radius = 0.25f;
            var rb = go.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.isKinematic = true;
            var proj = go.AddComponent<Projectile>();
            proj.isHostile = true;
            proj.speed = 15f;
            proj.damage = 1f;
            proj.lifetime = 4f;
            _cleanup.Add(go);
            return go;
        }

        private ArchitectHand CreateTestHand(Vector3 pos, GameObject projectileTemplate)
        {
            var profile = ScriptableObject.CreateInstance<EnemyVisualProfileSO>();
            _cleanup.Add(profile);

            var go = new GameObject("TestArchitectHand");
            go.SetActive(false);
            go.transform.position = pos;
            go.layer = GameConstants.LAYER_ENEMY >= 0 ? GameConstants.LAYER_ENEMY : 0;
            go.tag = GameConstants.TAG_ENEMY;
            go.AddComponent<BoxCollider>();
            var receiver = go.AddComponent<DamageReceiver>();
            receiver.useOverrides = true;
            var visuals = go.AddComponent<EnemyVisuals>();
            visuals.profile = profile;

            var visualRoot = new GameObject("VisualRoot").transform;
            visualRoot.SetParent(go.transform, false);
            var meshPivot = new GameObject("MeshPivot").transform;
            meshPivot.SetParent(visualRoot, false);
            var wallObj = new GameObject("WallObject");
            wallObj.transform.SetParent(meshPivot, false);
            var firePoint = new GameObject("FirePoint").transform;
            firePoint.SetParent(meshPivot, false);

            var hand = go.AddComponent<ArchitectHand>();
            hand.visualRoot = visualRoot;
            hand.meshPivot = meshPivot;
            hand.wallObject = wallObj;
            hand.firePoint = firePoint;
            hand.projectilePrefab = projectileTemplate;

            go.SetActive(true);
            _cleanup.Add(go);
            return hand;
        }

        private void BuildArena()
        {
            var arena = new GameObject("BossTestArena");
            _cleanup.Add(arena);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(arena.transform);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(28f, 1f, 28f);
            floor.layer = GameConstants.LAYER_GROUND >= 0 ? GameConstants.LAYER_GROUND : 0;

            int wallLayer = GameConstants.LAYER_WALL >= 0 ? GameConstants.LAYER_WALL : 0;
            CreateWall(arena.transform, "Wall_N", new Vector3(0f, 1.5f, 14f), new Vector3(28f, 3f, 1f), wallLayer);
            CreateWall(arena.transform, "Wall_S", new Vector3(0f, 1.5f, -14f), new Vector3(28f, 3f, 1f), wallLayer);
            CreateWall(arena.transform, "Wall_E", new Vector3(14f, 1.5f, 0f), new Vector3(1f, 3f, 28f), wallLayer);
            CreateWall(arena.transform, "Wall_W", new Vector3(-14f, 1.5f, 0f), new Vector3(1f, 3f, 28f), wallLayer);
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

        private (PlayerController player, BotInputSource bot) CreateTestPlayer(Vector3 pos)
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
            statsSO.dashCost = 20f;
            statsSO.maxGrit = 5;
            statsSO.maxFocus = 100f;
            _cleanup.Add(statsSO);

            var go = new GameObject("BossTestPlayer");
            go.SetActive(false);
            go.transform.position = pos;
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

        [UnityTest]
        public IEnumerator ArchitectController_PhaseTransitionAndDefeat_FireExactlyOnce()
        {
            var engagedEvent = ScriptableObject.CreateInstance<VoidEventChannelSO>();
            var phase2Event = ScriptableObject.CreateInstance<VoidEventChannelSO>();
            var defeatedEvent = ScriptableObject.CreateInstance<VoidEventChannelSO>();
            _cleanup.Add(engagedEvent);
            _cleanup.Add(phase2Event);
            _cleanup.Add(defeatedEvent);

            int engagedCount = 0;
            int phase2Count = 0;
            int defeatedCount = 0;
            engagedEvent.OnEventRaised += () => engagedCount++;
            phase2Event.OnEventRaised += () => phase2Count++;
            defeatedEvent.OnEventRaised += () => defeatedCount++;

            var go = new GameObject("TestArchitectBoss");
            go.SetActive(false);
            _cleanup.Add(go);

            var receiver = go.AddComponent<DamageReceiver>();
            var controller = go.AddComponent<ArchitectController>();
            controller.ConfigureEvents(engagedEvent, phase2Event, defeatedEvent);

            go.SetActive(true);
            yield return null;

            var bossStats = ScriptableObject.CreateInstance<EnemyStatsSO>();
            bossStats.maxHealth = 100f;
            bossStats.maxStagger = 10;
            bossStats.staggerDecay = 1f;
            _cleanup.Add(bossStats);
            receiver.Initialize(bossStats);

            Assert.AreEqual(1, engagedCount, "Boss engaged event should fire once on Start.");
            Assert.AreEqual(0, phase2Count);
            Assert.AreEqual(0, defeatedCount);

            // 100 -> 60 HP (above 50% threshold)
            receiver.TakeDamage(40f);
            Assert.AreEqual(0, phase2Count);
            Assert.AreEqual(0, defeatedCount);

            // 60 -> 45 HP (crosses 50% threshold)
            receiver.TakeDamage(15f);
            Assert.AreEqual(1, phase2Count, "Phase 2 must trigger when HP drops to <= 50%.");
            Assert.AreEqual(0, defeatedCount);

            // 45 -> 35 HP (must NOT re-trigger Phase 2)
            receiver.TakeDamage(10f);
            Assert.AreEqual(1, phase2Count, "Phase 2 must not fire more than once.");

            // Lethal damage -> Defeated once
            receiver.TakeDamage(100f);
            Assert.AreEqual(1, defeatedCount, "Boss defeated event must fire exactly once.");
            Assert.IsFalse(controller.enabled, "ArchitectController should disable itself after defeat.");
        }

        [UnityTest]
        public IEnumerator ArchitectHand_CombatWallShootDieAndRevive_LifecycleIsClean()
        {
            var projTemplate = CreateBossProjectileTemplate();
            var hand = CreateTestHand(new Vector3(0f, 1f, 6f), projTemplate);
            yield return null;

            Assert.IsTrue(hand.IsAlive());
            Assert.IsFalse(hand.wallObject.activeSelf);

            hand.SetWall(true);
            Assert.IsTrue(hand.wallObject.activeSelf);

            hand.Shoot(Vector3.zero, useForward: false, scale: 1f);
            yield return null;
            Assert.GreaterOrEqual(Object.FindObjectsOfType<Projectile>().Length, 1, "ArchitectHand.Shoot should spawn a pooled projectile.");

            var receiver = hand.GetComponent<DamageReceiver>();
            receiver.Kill(false);
            yield return null;

            Assert.IsFalse(hand.IsAlive());
            Assert.IsFalse(hand.wallObject.activeSelf, "Dying hand must disable its laser wall.");
            Assert.IsFalse(hand.GetComponent<Collider>().enabled, "Dying hand must disable its collider.");

            hand.Revive();
            yield return null;

            Assert.IsTrue(hand.IsAlive());
            Assert.IsTrue(hand.GetComponent<Collider>().enabled, "Revived hand must re-enable its collider.");
            Assert.IsFalse(receiver.IsDead, "Revived hand must restore VitalityModule.");
        }

        [UnityTest]
        public IEnumerator BossPatternProbe_KiterBot_DodgesIncomingProjectilesWithZeroErrors()
        {
            BuildArena();
            var projTemplate = CreateBossProjectileTemplate();
            var handLeft = CreateTestHand(new Vector3(-7f, 1f, 7f), projTemplate);
            var handRight = CreateTestHand(new Vector3(7f, 1f, 7f), projTemplate);
            var (player, bot) = CreateTestPlayer(new Vector3(0f, 0.05f, -3f));

            var kiterConfig = BotPersonaConfig.CreateKiter(606);
            kiterConfig.reactionDelaySeconds = 0.08f;
            kiterConfig.dodgeThreatRadius = 5.5f;
            bot.Configure(kiterConfig);

            var rigGo = new GameObject("BossProbeRig");
            _cleanup.Add(rigGo);
            _telemetry = rigGo.AddComponent<RunTelemetryLogger>();
            _telemetry.sampleIntervalSeconds = 0.15f;
            _telemetry.writeToDisk = true;
            _monitor = rigGo.AddComponent<SimulationMonitor>();
            _monitor.stuckTimeThreshold = 2.0f;
            _monitor.failOnLogErrors = true;

            _telemetry.BeginRun(player, controllerIdOverride: "Bot_BossProbe_Kiter", seed: 606, customOutputPath: GetTempTelemetryPath("boss_probe"));
            _monitor.Attach(player, _telemetry);

            if (ServiceLocator.TryGet<ITimeService>(out var timeService))
                timeService.SetTimeScale(3f);
            else
                Time.timeScale = 3f;

            float simElapsed = 0f;
            float fireTimer = 0f;
            const float fireInterval = 0.45f;
            const float probeDuration = 3.0f;

            while (simElapsed < probeDuration)
            {
                float dt = Time.deltaTime;
                simElapsed += dt;
                fireTimer -= dt;

                if (fireTimer <= 0f)
                {
                    fireTimer = fireInterval;
                    Vector3 targetPos = player.transform.position + Vector3.up * 1.0f;
                    handLeft.Shoot(targetPos, useForward: false, scale: 1f);
                    handRight.Shoot(targetPos, useForward: false, scale: 1f);
                }

                yield return null;
            }

            var summary = _telemetry.EndRun(survived: true);
            _monitor.Detach();

            TestContext.Out.WriteLine(
                $"[LIVE STRESS] Scene=BossArchitectProbe | Controller={summary.controllerId} | " +
                $"SimTime={summary.durationSeconds:F2}s | Dist={summary.distanceTraveled:F1}m | " +
                $"Dashes={summary.dashesUsed} | AvgFocus={summary.avgFocus:F1} | Stuck={summary.stuckSeconds:F2}s | " +
                $"Violations={summary.watchdogViolations} | Errors={_monitor.ErrorLogCount}");

            Assert.AreEqual(0, _monitor.ErrorLogCount);
            Assert.IsFalse(_monitor.HasViolations, $"Boss probe had unexpected violation: {(_monitor.HasViolations ? _monitor.Violations[0].category + ": " + _monitor.Violations[0].message : "")}");
            Assert.GreaterOrEqual(summary.dashesUsed, 1, "Kiter bot should dodge at least one incoming boss projectile.");
            Assert.Greater(summary.distanceTraveled, 5f);
        }
    }
}

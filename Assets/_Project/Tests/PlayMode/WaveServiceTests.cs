using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using DarkTowerTron.Core.Data;
using DarkTowerTron.Core.Patterns;
using DarkTowerTron.Core.Services;
using DarkTowerTron.Gameplay.Combat;
using DarkTowerTron.Systems.Waves;

namespace DarkTowerTron.Tests.PlayMode
{
    public class WaveServiceTests
    {
        private class WaveTestEnemyTracker : MonoBehaviour, IPoolable
        {
            public static readonly List<WaveTestEnemyTracker> Spawned = new List<WaveTestEnemyTracker>();

            public bool isVip;
            public DamageReceiver Receiver { get; private set; }

            private void Awake()
            {
                Receiver = GetComponent<DamageReceiver>();
            }

            public void OnSpawn()
            {
                if (Receiver == null) Receiver = GetComponent<DamageReceiver>();
                if (!Spawned.Contains(this)) Spawned.Add(this);
            }

            public void OnDespawn()
            {
                Spawned.Remove(this);
            }
        }

        private readonly List<Object> _cleanup = new List<Object>();
        private IWaveService _waveService;
        private GameObject _createdWaveServiceGo;

        [SetUp]
        public void SetUp()
        {
            WaveTestEnemyTracker.Spawned.Clear();
            if (!ServiceLocator.TryGet(out _waveService))
            {
                _createdWaveServiceGo = new GameObject("TestWaveService");
                _waveService = _createdWaveServiceGo.AddComponent<WaveService>();
            }
            _waveService.CancelWave();
        }

        [TearDown]
        public void TearDown()
        {
            if (_waveService is Object waveObj && waveObj != null)
            {
                _waveService.CancelWave();
            }
            WaveTestEnemyTracker.Spawned.Clear();

            for (int i = 0; i < _cleanup.Count; i++)
            {
                if (_cleanup[i] != null) Object.DestroyImmediate(_cleanup[i]);
            }
            _cleanup.Clear();

            if (_createdWaveServiceGo != null)
            {
                Object.DestroyImmediate(_createdWaveServiceGo);
                _createdWaveServiceGo = null;
            }
            _waveService = null;
        }

        private GameObject CreateEnemyTemplate(string name, bool isVip)
        {
            var go = new GameObject(name);
            go.SetActive(false);

            var receiver = go.AddComponent<DamageReceiver>();
            receiver.useOverrides = true;

            var tracker = go.AddComponent<WaveTestEnemyTracker>();
            tracker.isVip = isVip;

            _cleanup.Add(go);
            return go;
        }

        private List<Transform> CreateSpawnPoints(int count)
        {
            var points = new List<Transform>();
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject($"SpawnPoint_{i}");
                go.transform.position = new Vector3(i * 2f, 0f, 0f);
                _cleanup.Add(go);
                points.Add(go.transform);
            }
            return points;
        }

        [UnityTest]
        public IEnumerator EliminationWave_CompletesWhenAllEnemiesDie()
        {
            var enemyTemplate = CreateEnemyTemplate("WaveTest_ElimEnemy", isVip: false);
            var spawnPoints = CreateSpawnPoints(2);

            var wave = ScriptableObject.CreateInstance<WaveDefinitionSO>();
            wave.waveName = "Test Elimination";
            wave.type = EncounterType.Elimination;
            wave.entries = new List<WaveEntry>
            {
                new WaveEntry { enemyPrefab = enemyTemplate, count = 2, rate = 0f, spawnPointIndex = -1 }
            };
            wave.gruntPrefabs = new GameObject[0];
            wave.maxGrunts = 0;
            _cleanup.Add(wave);

            // Allow WaveService.Start() to resolve IPoolService from ServiceLocator
            yield return null;

            bool completed = false;
            bool started = _waveService.StartWave(wave, spawnPoints, () => completed = true);
            Assert.IsTrue(started, "WaveService rejected elimination wave.");

            float waitSpawn = 0f;
            while (WaveTestEnemyTracker.Spawned.Count < 2 && waitSpawn < 3f)
            {
                waitSpawn += Time.deltaTime;
                yield return null;
            }
            Assert.AreEqual(2, WaveTestEnemyTracker.Spawned.Count, "Expected 2 spawned enemies.");

            var snapshot = new List<WaveTestEnemyTracker>(WaveTestEnemyTracker.Spawned);
            foreach (var e in snapshot)
            {
                e.Receiver.Kill(true);
            }

            float waitDone = 0f;
            while (!completed && waitDone < 3f)
            {
                waitDone += Time.deltaTime;
                yield return null;
            }

            Assert.IsTrue(completed, "Elimination wave did not complete after killing all spawned enemies.");
            Assert.IsFalse(_waveService.IsWaveActive);
        }

        [UnityTest]
        public IEnumerator ReinforcementWave_CompletesWhenEssentialsDie_WithoutDoubleCounting()
        {
            var vipTemplate = CreateEnemyTemplate("WaveTest_VIP", isVip: true);
            var gruntTemplate = CreateEnemyTemplate("WaveTest_Grunt", isVip: false);
            var spawnPoints = CreateSpawnPoints(2);

            var wave = ScriptableObject.CreateInstance<WaveDefinitionSO>();
            wave.waveName = "Test Reinforcement";
            wave.type = EncounterType.Reinforcement;
            wave.entries = new List<WaveEntry>
            {
                new WaveEntry { enemyPrefab = vipTemplate, count = 2, rate = 0f, spawnPointIndex = -1 }
            };
            wave.gruntPrefabs = new[] { gruntTemplate };
            wave.maxGrunts = 2;
            wave.gruntSpawnRate = 0.05f;
            _cleanup.Add(wave);

            // Allow WaveService.Start() to resolve IPoolService from ServiceLocator
            yield return null;

            bool completed = false;
            bool started = _waveService.StartWave(wave, spawnPoints, () => completed = true);
            Assert.IsTrue(started, "WaveService rejected reinforcement wave.");

            float waitSpawn = 0f;
            while (waitSpawn < 3f)
            {
                int vips = 0;
                int grunts = 0;
                foreach (var e in WaveTestEnemyTracker.Spawned)
                {
                    if (e.isVip) vips++;
                    else grunts++;
                }
                if (vips >= 2 && grunts >= 1) break;
                waitSpawn += Time.deltaTime;
                yield return null;
            }

            var vipsToKill = new List<WaveTestEnemyTracker>();
            foreach (var e in WaveTestEnemyTracker.Spawned)
            {
                if (e.isVip) vipsToKill.Add(e);
            }
            Assert.AreEqual(2, vipsToKill.Count, "Expected exactly 2 spawned VIP enemies.");

            // Kill ONLY the VIPs while grunts remain alive
            foreach (var vip in vipsToKill)
            {
                vip.Receiver.Kill(true);
            }

            float waitDone = 0f;
            while (!completed && waitDone < 3f)
            {
                waitDone += Time.deltaTime;
                yield return null;
            }

            Assert.IsTrue(completed, "Reinforcement wave did not complete after killing all VIPs (possible double-count deadlock).");
            Assert.IsFalse(_waveService.IsWaveActive);
        }
    }
}

using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using DarkTowerTron.Core.Patterns;
using DarkTowerTron.Core.Services;

namespace DarkTowerTron.Tests.PlayMode
{
    public class PoolServiceTests
    {
        private class PoolableSpy : MonoBehaviour, IPoolable
        {
            public int SpawnCount { get; private set; }
            public int DespawnCount { get; private set; }

            public void OnSpawn() => SpawnCount++;
            public void OnDespawn() => DespawnCount++;
        }

        private readonly List<GameObject> _cleanup = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _cleanup)
            {
                if (go != null) Object.Destroy(go);
            }
            _cleanup.Clear();
        }

        private GameObject CreateTemplate(string name)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.AddComponent<PoolableSpy>();
            _cleanup.Add(go);
            return go;
        }

        [UnityTest]
        public IEnumerator SpawnAndDespawn_ReusesInstanceAndCallsIPoolable()
        {
            Assert.IsTrue(ServiceLocator.TryGet<IPoolService>(out var pool), "IPoolService must be registered by Bootstrapper.");

            var template = CreateTemplate("PoolTestTemplate_Reuse");
            var first = pool.Spawn(template, Vector3.zero, Quaternion.identity);
            var spy = first.GetComponent<PoolableSpy>();

            Assert.AreEqual(1, spy.SpawnCount);
            Assert.AreEqual(0, spy.DespawnCount);

            pool.Despawn(first);
            yield return null;

            Assert.IsFalse(first.activeSelf);
            Assert.AreEqual(1, spy.DespawnCount);

            var second = pool.Spawn(template, Vector3.one, Quaternion.identity);
            Assert.AreSame(first, second, "PoolService should reuse despawned instance.");
            Assert.AreEqual(2, spy.SpawnCount);
            Assert.IsTrue(second.activeSelf);

            pool.Despawn(second);
        }

        [UnityTest]
        public IEnumerator DuplicateDespawn_IsIgnoredAndDoesNotCorruptQueue()
        {
            Assert.IsTrue(ServiceLocator.TryGet<IPoolService>(out var pool), "IPoolService must be registered by Bootstrapper.");

            var template = CreateTemplate("PoolTestTemplate_Dup");
            var first = pool.Spawn(template, Vector3.zero, Quaternion.identity);
            var spy = first.GetComponent<PoolableSpy>();

            pool.Despawn(first);

            LogAssert.Expect(LogType.Warning, new Regex("Duplicate Despawn"));
            pool.Despawn(first);
            yield return null;

            Assert.AreEqual(1, spy.DespawnCount, "Duplicate Despawn must not invoke OnDespawn a second time.");

            var second = pool.Spawn(template, Vector3.zero, Quaternion.identity);
            var third = pool.Spawn(template, Vector3.right, Quaternion.identity);

            Assert.AreSame(first, second);
            Assert.AreNotSame(second, third, "Duplicate Despawn must not enqueue the same instance twice.");

            pool.Despawn(second);
            pool.Despawn(third);
        }
    }
}

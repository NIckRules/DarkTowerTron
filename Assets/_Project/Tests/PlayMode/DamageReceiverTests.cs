using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using DarkTowerTron.Core.Data;
using DarkTowerTron.Gameplay.Combat;

namespace DarkTowerTron.Tests.PlayMode
{
    public class DamageReceiverTests
    {
        private readonly List<Object> _cleanup = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _cleanup.Count; i++)
            {
                if (_cleanup[i] != null) Object.Destroy(_cleanup[i]);
            }
            _cleanup.Clear();
        }

        private (DamageReceiver receiver, EnemyStatsSO stats) CreateTestReceiver(float maxHealth = 10f, int maxStagger = 3)
        {
            var go = new GameObject("TestDamageReceiver");
            _cleanup.Add(go);

            var receiver = go.AddComponent<DamageReceiver>();
            var stats = ScriptableObject.CreateInstance<EnemyStatsSO>();
            stats.maxHealth = maxHealth;
            stats.maxStagger = maxStagger;
            stats.staggerDecay = 1f;
            _cleanup.Add(stats);

            receiver.Initialize(stats);
            return (receiver, stats);
        }

        [UnityTest]
        public IEnumerator Kill_RewardTrue_DispatchesDeathExactlyOnce()
        {
            var (receiver, _) = CreateTestReceiver();
            int onDeathCount = 0;
            int onDeathProcessedCount = 0;
            bool lastReward = false;

            receiver.OnDeath += () => onDeathCount++;
            receiver.OnDeathProcessed += (_, reward) =>
            {
                onDeathProcessedCount++;
                lastReward = reward;
            };

            receiver.Kill(true);
            yield return null;

            Assert.AreEqual(1, onDeathCount);
            Assert.AreEqual(1, onDeathProcessedCount);
            Assert.IsTrue(lastReward);
            Assert.IsTrue(receiver.IsDead);
        }

        [UnityTest]
        public IEnumerator Kill_RewardFalse_PreservesRewardFalseAndDispatchesOnce()
        {
            var (receiver, _) = CreateTestReceiver();
            int onDeathCount = 0;
            int onDeathProcessedCount = 0;
            bool lastReward = true;

            receiver.OnDeath += () => onDeathCount++;
            receiver.OnDeathProcessed += (_, reward) =>
            {
                onDeathProcessedCount++;
                lastReward = reward;
            };

            receiver.Kill(false);
            yield return null;

            Assert.AreEqual(1, onDeathCount);
            Assert.AreEqual(1, onDeathProcessedCount);
            Assert.IsFalse(lastReward);
            Assert.IsTrue(receiver.IsDead);
        }

        [UnityTest]
        public IEnumerator NaturalHpDepletion_DispatchesDeathExactlyOnce()
        {
            var (receiver, _) = CreateTestReceiver(maxHealth: 10f);
            int onDeathCount = 0;
            int onDeathProcessedCount = 0;
            bool lastReward = false;

            receiver.OnDeath += () => onDeathCount++;
            receiver.OnDeathProcessed += (_, reward) =>
            {
                onDeathProcessedCount++;
                lastReward = reward;
            };

            receiver.TakeDamage(15f);
            yield return null;

            Assert.AreEqual(1, onDeathCount);
            Assert.AreEqual(1, onDeathProcessedCount);
            Assert.IsTrue(lastReward);
            Assert.IsTrue(receiver.IsDead);
        }

        [UnityTest]
        public IEnumerator OnSpawn_ResetsDeadStateSoEnemyCanDieAgain()
        {
            var (receiver, _) = CreateTestReceiver(maxHealth: 10f);
            int onDeathProcessedCount = 0;
            receiver.OnDeathProcessed += (_, __) => onDeathProcessedCount++;

            receiver.Kill(true);
            Assert.AreEqual(1, onDeathProcessedCount);
            Assert.IsTrue(receiver.IsDead);

            receiver.OnDespawn();
            receiver.OnSpawn();
            yield return null;

            Assert.IsFalse(receiver.IsDead);
            receiver.Kill(true);
            Assert.AreEqual(2, onDeathProcessedCount);
        }
    }
}

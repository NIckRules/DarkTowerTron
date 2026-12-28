using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using DarkTowerTron.Core.Data;
using DarkTowerTron.Gameplay.Combat;
using DarkTowerTron.Gameplay.Enemies;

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

        [UnityTest]
        public IEnumerator EnemyController_AddedBeforeDamageReceiver_SubscribesAndFlashesOnFirstSpawnStagger()
        {
            var go = new GameObject("TestFirstSpawnStaggerEnemy");
            go.SetActive(false);
            _cleanup.Add(go);

            var meshFilter = go.AddComponent<MeshFilter>();
            meshFilter.sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var renderer = go.AddComponent<MeshRenderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Assert.IsNotNull(shader, "Expected URP Lit or Standard shader.");
            var mat = new Material(shader);
            Color baseColor = new Color(0.1f, 0.2f, 0.9f, 1f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            renderer.sharedMaterial = mat;
            _cleanup.Add(mat);

            var profile = ScriptableObject.CreateInstance<EnemyVisualProfileSO>();
            profile.hitFlashDuration = 0.1f;
            profile.staggerPulseDuration = 0.4f;
            profile.dangerPulseColor = Color.red;
            _cleanup.Add(profile);

            var stats = ScriptableObject.CreateInstance<EnemyStatsSO>();
            stats.maxHealth = 10f;
            stats.maxStagger = 2;
            stats.staggerDecay = 0.01f;
            _cleanup.Add(stats);

            // Match real enemy prefab component ordering: EnemyController ABOVE DamageReceiver!
            var motor = go.AddComponent<EnemyMotor>();
            motor.stats = stats;
            var controller = go.AddComponent<EnemyController>();
            var visuals = go.GetComponent<EnemyVisuals>() ?? go.AddComponent<EnemyVisuals>();
            visuals.profile = profile;
            go.AddComponent<VitalityModule>();
            go.AddComponent<StaggerModule>();
            var receiver = go.AddComponent<DamageReceiver>();

            go.SetActive(true);
            receiver.Initialize(stats);

            yield return null;

            receiver.TakeDamage(new DamageInfo { damageAmount = 0f, staggerAmount = 2, damageType = DamageType.Generic });
            yield return null;

            Assert.IsTrue(receiver.IsStaggered, "Enemy should be staggered after 2 stagger damage.");
            Assert.IsTrue(controller.IsStaggered, "EnemyController.IsStaggered should match DamageReceiver.");

            var mpb = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(mpb);
            Assert.IsFalse(mpb.isEmpty, "Expected EnemyVisuals to write a stagger color to MaterialPropertyBlock on first spawn.");

            Color actual = renderer.sharedMaterial.HasProperty("_BaseColor")
                ? mpb.GetColor("_BaseColor")
                : mpb.GetColor("_Color");
            float diff = Mathf.Abs(actual.r - baseColor.r) + Mathf.Abs(actual.g - baseColor.g) + Mathf.Abs(actual.b - baseColor.b);
            Assert.Greater(diff, 0.25f, $"Expected stagger flash color ({actual}) to differ visibly from base color ({baseColor}).");
        }
    }
}

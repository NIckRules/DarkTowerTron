using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using DarkTowerTron.Core.Data;
using DarkTowerTron.Gameplay.Combat;

namespace DarkTowerTron.Tests.PlayMode
{
    public class ShieldHitboxTests
    {
        private readonly List<Object> _cleanup = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _cleanup.Count; i++)
            {
                if (_cleanup[i] != null) Object.DestroyImmediate(_cleanup[i]);
            }
            _cleanup.Clear();
        }

        private (DamageReceiver receiver, ShieldHitbox shield, BoxCollider shieldCollider, MeshRenderer renderer) CreateGuardianWithShield(float maxHeat = 20f)
        {
            var root = new GameObject("TestGuardian");
            _cleanup.Add(root);

            var stats = ScriptableObject.CreateInstance<EnemyStatsSO>();
            stats.maxHealth = 10f;
            stats.maxStagger = 9;
            stats.staggerDecay = 0.5f;
            _cleanup.Add(stats);

            var receiver = root.AddComponent<DamageReceiver>();
            receiver.Initialize(stats);

            var shieldGo = new GameObject("Shield_Visual");
            shieldGo.transform.SetParent(root.transform, false);
            shieldGo.transform.localPosition = new Vector3(0f, 0f, 1f);

            var filter = shieldGo.AddComponent<MeshFilter>();
            filter.sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var renderer = shieldGo.AddComponent<MeshRenderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader);
            renderer.sharedMaterial = mat;
            _cleanup.Add(mat);

            var col = shieldGo.AddComponent<BoxCollider>();

            shieldGo.SetActive(false);
            var shield = shieldGo.AddComponent<ShieldHitbox>();
            shield.maxHeat = maxHeat;
            shield.coolDownRate = 0f;
            shield.staggerToHeatMultiplier = 10f;
            shield.reflectProjectiles = true;
            shield.shieldRenderer = renderer;
            shieldGo.SetActive(true);

            return (receiver, shield, col, renderer);
        }

        [UnityTest]
        public IEnumerator ProjectileHits_HeatShieldAndDeflectAsHostile()
        {
            var (receiver, shield, _, _) = CreateGuardianWithShield(maxHeat: 20f);

            var projGo = new GameObject("TestFriendlyProjectile");
            _cleanup.Add(projGo);
            var proj = projGo.AddComponent<Projectile>();
            proj.isHostile = false;
            proj.Initialize(Vector3.forward);

            float initialHp = receiver.CurrentHealth;
            shield.TakeDamage(new DamageInfo
            {
                damageAmount = 0f,
                staggerAmount = 1,
                source = projGo,
                damageType = DamageType.Projectile
            });
            yield return null;

            Assert.AreEqual(10f, shield.CurrentHeat, 0.01f);
            Assert.IsFalse(shield.isBroken);
            Assert.IsTrue(proj.isHostile, "Deflected projectile should become hostile.");
            Assert.AreEqual(initialHp, receiver.CurrentHealth, 0.01f, "Intact shield should absorb damage.");
        }

        [UnityTest]
        public IEnumerator MeleeAttack_ColdShieldStaysIntact_OverheatedShieldShatters()
        {
            var (receiver, shield, col, renderer) = CreateGuardianWithShield(maxHeat: 20f);

            shield.TakeDamage(new DamageInfo { damageAmount = 1f, damageType = DamageType.Melee });
            yield return null;

            Assert.IsFalse(shield.isBroken, "Cold shield must survive Melee hit.");
            Assert.IsTrue(renderer.enabled);
            Assert.IsTrue(col.enabled);

            // Heat shield to maxHeat (2 projectile hits * 10 heat each)
            shield.TakeDamage(new DamageInfo { damageAmount = 0f, staggerAmount = 1, damageType = DamageType.Projectile });
            shield.TakeDamage(new DamageInfo { damageAmount = 0f, staggerAmount = 1, damageType = DamageType.Projectile });
            Assert.IsTrue(shield.IsOverheated);

            shield.TakeDamage(new DamageInfo { damageAmount = 1f, damageType = DamageType.Melee });
            yield return null;

            Assert.IsTrue(shield.isBroken, "Overheated shield must shatter on Melee hit.");
            Assert.IsFalse(renderer.enabled);
            Assert.IsFalse(col.enabled);

            float hpBefore = receiver.CurrentHealth;
            shield.TakeDamage(new DamageInfo { damageAmount = 2f, damageType = DamageType.Melee });
            Assert.Less(receiver.CurrentHealth, hpBefore, "Damage after shatter must reach main DamageReceiver.");
        }

        [UnityTest]
        public IEnumerator RedirectedProjectile_InstantlyShattersShield()
        {
            var (_, shield, col, renderer) = CreateGuardianWithShield(maxHeat: 100f);

            shield.TakeDamage(new DamageInfo
            {
                damageAmount = 1f,
                damageType = DamageType.Projectile,
                isRedirected = true
            });
            yield return null;

            Assert.IsTrue(shield.isBroken, "Redirected (parried) projectile must instantly shatter the shield.");
            Assert.IsFalse(renderer.enabled);
            Assert.IsFalse(col.enabled);
        }
    }
}

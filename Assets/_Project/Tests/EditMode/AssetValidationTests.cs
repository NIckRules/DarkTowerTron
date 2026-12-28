using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using DarkTowerTron.Core.AudioSystem;
using DarkTowerTron.Core.Data;
using DarkTowerTron.Gameplay.Combat;
using DarkTowerTron.Gameplay.Environment;

namespace DarkTowerTron.Tests.EditMode
{
    public class AssetValidationTests
    {
        [Test]
        public void WaveDefinitions_HaveValidEntriesAndDamageReceivers()
        {
            string[] guids = AssetDatabase.FindAssets("t:WaveDefinitionSO");
            Assert.IsNotEmpty(guids, "Expected at least one WaveDefinitionSO asset in the project.");

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var wave = AssetDatabase.LoadAssetAtPath<WaveDefinitionSO>(path);
                Assert.IsNotNull(wave, $"Failed to load WaveDefinitionSO at {path}");
                Assert.IsNotNull(wave.entries, $"{path}: entries list is null.");

                for (int i = 0; i < wave.entries.Count; i++)
                {
                    var entry = wave.entries[i];
                    Assert.IsTrue(entry.enemyPrefab != null, $"{path}: entry[{i}].enemyPrefab is null or missing.");
                    Assert.Greater(entry.count, 0, $"{path}: entry[{i}].count must be > 0.");
                    Assert.GreaterOrEqual(entry.rate, 0f, $"{path}: entry[{i}].rate must be >= 0.");
                    Assert.IsNotNull(entry.enemyPrefab.GetComponent<DamageReceiver>(),
                        $"{path}: entry[{i}] prefab '{entry.enemyPrefab.name}' is missing DamageReceiver.");
                }

                if (wave.gruntPrefabs != null)
                {
                    for (int i = 0; i < wave.gruntPrefabs.Length; i++)
                    {
                        var grunt = wave.gruntPrefabs[i];
                        Assert.IsTrue(grunt != null, $"{path}: gruntPrefabs[{i}] is null or missing.");
                        Assert.IsNotNull(grunt.GetComponent<DamageReceiver>(),
                            $"{path}: gruntPrefabs[{i}] '{grunt.name}' is missing DamageReceiver.");
                    }
                }
            }
        }

        [Test]
        public void PlayerStatsAssets_HaveValidPositiveTimings()
        {
            string[] guids = AssetDatabase.FindAssets("t:PlayerStatsSO");
            Assert.IsNotEmpty(guids, "Expected at least one PlayerStatsSO asset in the project.");

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var stats = AssetDatabase.LoadAssetAtPath<PlayerStatsSO>(path);
                Assert.IsNotNull(stats, $"Failed to load PlayerStatsSO at {path}");
                Assert.Greater(stats.moveSpeed, 0f, $"{path}: moveSpeed must be > 0.");
                Assert.Greater(stats.dashDuration, 0f, $"{path}: dashDuration must be > 0.");
                Assert.Greater(stats.dashCooldown, 0f, $"{path}: dashCooldown must be > 0.");
                Assert.GreaterOrEqual(stats.maxGrit, 1, $"{path}: maxGrit must be >= 1.");
                Assert.Greater(stats.maxFocus, 0f, $"{path}: maxFocus must be > 0.");
            }
        }

        [Test]
        public void EnemyStatsAssets_HaveValidHealthAndStagger()
        {
            string[] guids = AssetDatabase.FindAssets("t:EnemyStatsSO");
            Assert.IsNotEmpty(guids, "Expected at least one EnemyStatsSO asset in the project.");

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var stats = AssetDatabase.LoadAssetAtPath<EnemyStatsSO>(path);
                Assert.IsNotNull(stats, $"Failed to load EnemyStatsSO at {path}");
                Assert.GreaterOrEqual(stats.maxHealth, 1f, $"{path}: maxHealth must be >= 1.");
                Assert.GreaterOrEqual(stats.maxStagger, 1, $"{path}: maxStagger must be >= 1.");
                Assert.Greater(stats.staggerDecay, 0f, $"{path}: staggerDecay must be > 0.");
            }
        }

        [Test]
        public void MusicProfiles_FillLayerVolumes_WritesFourFiniteValues()
        {
            string[] guids = AssetDatabase.FindAssets("t:MusicProfileSO");
            Assert.IsNotEmpty(guids, "Expected at least one MusicProfileSO asset in the project.");

            float[] buffer = new float[4];
            float[] intensities = { 0f, 0.5f, 1f };

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var profile = AssetDatabase.LoadAssetAtPath<MusicProfileSO>(path);
                Assert.IsNotNull(profile, $"Failed to load MusicProfileSO at {path}");

                foreach (float intensity in intensities)
                {
                    profile.FillLayerVolumes(intensity, buffer);
                    for (int i = 0; i < buffer.Length; i++)
                    {
                        float v = buffer[i];
                        Assert.IsFalse(float.IsNaN(v) || float.IsInfinity(v),
                            $"{path}: layer[{i}] volume is not finite at intensity {intensity}.");
                        Assert.GreaterOrEqual(v, 0f,
                            $"{path}: layer[{i}] volume is negative ({v}) at intensity {intensity}.");
                    }
                }
            }
        }

        [Test]
        public void ZoneModulePrefabs_HavePositiveTileSizeAndValidWallSet()
        {
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Environment/Modules" });
            Assert.IsNotEmpty(guids, "Expected module prefabs under Assets/Prefabs/Environment/Modules.");

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, $"Failed to load prefab at {path}");

                var zone = prefab.GetComponent<Zone>();
                if (zone == null) continue;

                Assert.Greater(zone.tileSize, 0f, $"{path}: Zone.tileSize must be > 0.");
                if (zone.wallSet != null)
                {
                    for (int i = 0; i < zone.wallSet.Count; i++)
                    {
                        Assert.IsNotNull(zone.wallSet[i].prefab, $"{path}: wallSet[{i}].prefab is null.");
                    }
                }
            }
        }

        [Test]
        public void CorePrefabs_HaveNoMissingScripts()
        {
            var paths = new List<string>
            {
                "Assets/_Project/Core/Resources/[GlobalSystems].prefab",
                "Assets/Prefabs/Systems/[SYSTEM].prefab",
                "Assets/Prefabs/Player/Char_Player_Striker.prefab",
                "Assets/Prefabs/Enemies/Enemy_Guardian_Elite.prefab"
            };

            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Combat" }))
                paths.Add(AssetDatabase.GUIDToAssetPath(guid));

            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Enemies/Fodder" }))
                paths.Add(AssetDatabase.GUIDToAssetPath(guid));

            foreach (string path in paths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.IsNotNull(prefab, $"Failed to load prefab at {path}");

                var transforms = prefab.GetComponentsInChildren<Transform>(true);
                foreach (var t in transforms)
                {
                    int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                    Assert.AreEqual(0, missing, $"{path}: GameObject '{t.name}' has {missing} missing script(s).");
                }
            }
        }
    }
}

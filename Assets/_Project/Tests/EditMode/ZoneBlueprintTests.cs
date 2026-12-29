using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using DarkTowerTron.Gameplay.Editor;
using DarkTowerTron.Gameplay.Environment;
using DarkTowerTron.Gameplay.Environment.Blueprints;

namespace DarkTowerTron.Tests.EditMode
{
    public class ZoneBlueprintTests
    {
        [Test]
        public void AllBlueprintFiles_AreValidAndReferenceExistingAssets()
        {
            string dir = ZoneBuilder.DefaultBlueprintsFolder;
            Assert.IsTrue(Directory.Exists(dir), $"Blueprints folder missing: {dir}");

            string[] files = Directory.GetFiles(dir, "*.json", SearchOption.AllDirectories);
            Assert.IsNotEmpty(files, $"Expected at least one blueprint JSON under {dir}.");

            foreach (string file in files)
            {
                string json = File.ReadAllText(file);
                ZoneBlueprint bp = ZoneBlueprint.FromJson(json);
                Assert.IsNotNull(bp, $"Failed to parse blueprint JSON: {file}");

                BlueprintValidationResult result = ZoneBlueprintValidator.Validate(bp);
                Assert.IsTrue(result.IsValid,
                    $"Blueprint '{file}' validation failed:\n  - {string.Join("\n  - ", result.Errors)}");

                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>(bp.floorPrefabPath),
                    $"{file}: missing floorPrefabPath '{bp.floorPrefabPath}'.");

                if (result.CornerTileCount > 0)
                {
                    Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>(bp.cornerPrefabPath),
                        $"{file}: missing cornerPrefabPath '{bp.cornerPrefabPath}'.");
                }

                if (result.BarrelCount > 0)
                {
                    Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>(bp.barrelPrefabPath),
                        $"{file}: missing barrelPrefabPath '{bp.barrelPrefabPath}'.");
                }

                if (result.AnchorCount > 0)
                {
                    Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>(bp.anchorPrefabPath),
                        $"{file}: missing anchorPrefabPath '{bp.anchorPrefabPath}'.");
                }

                if (bp.waveAssetPaths != null)
                {
                    foreach (string wavePath in bp.waveAssetPaths)
                    {
                        Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<ScriptableObject>(wavePath),
                            $"{file}: missing wave asset '{wavePath}'.");
                    }
                }
            }
        }

        [Test]
        public void Validator_RejectsDisconnectedEntryAndExit()
        {
            var bp = new ZoneBlueprint
            {
                zoneId = "DISCONNECTED_TEST",
                tileSize = 5f,
                grid = new[]
                {
                    "..X..",
                    "#####",
                    "..E.."
                }
            };

            BlueprintValidationResult result = ZoneBlueprintValidator.Validate(bp);
            Assert.IsFalse(result.IsValid, "Expected validator to reject disconnected Entry/Exit.");
            Assert.IsNotEmpty(result.Errors);
            Assert.IsTrue(result.Errors.Exists(e => e.Contains("not reachable")),
                $"Expected reachability error, got: {string.Join("; ", result.Errors)}");
        }

        [Test]
        public void Validator_AllowsReachabilityAcrossSingleTileDashGap()
        {
            var bp = new ZoneBlueprint
            {
                zoneId = "GAP_REACH_TEST",
                tileSize = 5f,
                grid = new[]
                {
                    "..X..",
                    "##G##",
                    "..E.."
                }
            };

            BlueprintValidationResult result = ZoneBlueprintValidator.Validate(bp);
            Assert.IsTrue(result.IsValid,
                $"Expected single-tile Dash Gap 'G' to allow BFS reachability, got: {string.Join("; ", result.Errors)}");
        }

        [Test]
        public void Validator_AllowsReachabilityAcrossWideAerialAnchorChasm()
        {
            var bp = new ZoneBlueprint
            {
                zoneId = "WIDE_ANCHOR_REACH_TEST",
                tileSize = 5f,
                grid = new[]
                {
                    "..E.GV.X.."
                }
            };

            BlueprintValidationResult result = ZoneBlueprintValidator.Validate(bp);
            Assert.IsTrue(result.IsValid,
                $"Expected wide chasm with aerial anchor 'V' to allow BFS reachability, got: {string.Join("; ", result.Errors)}");
        }

        [Test]
        public void Validator_RejectsDoubleDashGapWithoutAerialAnchor()
        {
            var bp = new ZoneBlueprint
            {
                zoneId = "DOUBLE_GAP_REJECT_TEST",
                tileSize = 5f,
                grid = new[]
                {
                    "..E.GG.X.."
                }
            };

            BlueprintValidationResult result = ZoneBlueprintValidator.Validate(bp);
            Assert.IsFalse(result.IsValid, "Expected validator to reject double Dash Gap 'GG' without aerial anchor.");
            Assert.IsTrue(result.Errors.Exists(e => e.Contains("not reachable")),
                $"Expected reachability error, got: {string.Join("; ", result.Errors)}");
        }

        [Test]
        public void BuildFromJsonPath_DemoBlueprint_ProducesValidZonePrefab()
        {
            string jsonPath = ZoneBuilder.DefaultDemoBlueprint;
            Assert.IsTrue(File.Exists(jsonPath), $"Demo blueprint missing: {jsonPath}");

            ZoneBlueprint bp = ZoneBlueprint.FromJson(File.ReadAllText(jsonPath));
            BlueprintValidationResult validation = ZoneBlueprintValidator.Validate(bp);
            Assert.IsTrue(validation.IsValid, $"Demo blueprint invalid: {string.Join("; ", validation.Errors)}");

            GameObject prefab = ZoneBuilder.BuildFromJsonPath(jsonPath, renderPreview: false);
            Assert.IsNotNull(prefab, "ZoneBuilder.BuildFromJsonPath returned null.");

            // Check no missing scripts on prefab hierarchy
            foreach (var tr in prefab.GetComponentsInChildren<Transform>(true))
            {
                int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(tr.gameObject);
                Assert.AreEqual(0, missing, $"Prefab '{prefab.name}' child '{tr.name}' has {missing} missing script(s).");
            }

            var zone = prefab.GetComponent<Zone>();
            Assert.IsNotNull(zone, "Generated prefab missing Zone component.");
            Assert.AreEqual(bp.zoneId, zone.zoneID);
            Assert.IsNotNull(zone.EntryPoint, "Generated Zone missing EntryPoint.");
            Assert.IsNotNull(zone.ExitPoint, "Generated Zone missing ExitPoint.");

            var tiles = prefab.GetComponentsInChildren<TileInfo>(true);
            Assert.AreEqual(validation.FloorTileCount, tiles.Length, "Generated tile count does not match blueprint floor count.");

            int wallCount = 0;
            for (int i = 0; i < prefab.transform.childCount; i++)
            {
                if (prefab.transform.GetChild(i).name.StartsWith("Wall_"))
                    wallCount++;
            }
            Assert.Greater(wallCount, 0, "Expected baked perimeter walls (> 0) on generated Zone prefab.");

            Assert.IsNotNull(prefab.GetComponentInChildren<ArenaController>(true),
                "Expected ArenaController wired when waveAssetPaths is non-empty.");
        }
    }
}

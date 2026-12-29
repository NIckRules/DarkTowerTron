using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using DarkTowerTron.Core.Events;
using DarkTowerTron.Gameplay.Environment;
using DarkTowerTron.Gameplay.Player;
using DarkTowerTron.Systems.Waves;

namespace DarkTowerTron.Gameplay.Editor
{
    /// <summary>
    /// Creates and manages the reusable Arena template scene and assembles playable
    /// test scenes from generated modular <see cref="Zone"/> prefabs.
    /// </summary>
    public static class ZoneSceneBuilder
    {
        public const string TemplateScenePath = "Assets/Scenes/Templates/Template_Arena.unity";
        private const string SystemPrefabPath = "Assets/Prefabs/Systems/[SYSTEM].prefab";
        private const string PlayerPrefabPath = "Assets/Prefabs/Player/Char_Player_Striker.prefab";
        private const string VoidPrefabPath = "Assets/Prefabs/Environment/Props/Prop_Trigger_Void.prefab";
        private const string VictoryEventPath = "Assets/Data/Events/System/Event_Game_Victory.asset";
        private const string EnemyKilledEventPath = "Assets/Data/Events/Combat/Event_EnemyKilled.asset";
        private const string WaveStartedEventPath = "Assets/Data/Events/Event_Wave_Started.asset";
        private const string WaveClearedEventPath = "Assets/Data/Events/Event_Wave_Cleared.asset";
        private const string SpawnTelegraphPrefabPath = "Assets/Prefabs/VFX/VFX_Spawn_Ring.prefab";

        [MenuItem("Tools/DarkTowerTron/Rebuild Arena Template Scene")]
        public static void RebuildTemplateScene()
        {
            EnsureTemplateSceneExists(forceRebuild: true);
        }

        public static void EnsureTemplateSceneExists(bool forceRebuild = false)
        {
            if (!forceRebuild && File.Exists(TemplateScenePath))
                return;

            string dir = Path.GetDirectoryName(TemplateScenePath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            InstantiateRequiredPrefab(SystemPrefabPath, "SYSTEM");
            var playerGo = InstantiateRequiredPrefab(PlayerPrefabPath, "Player");
            if (playerGo != null)
                playerGo.transform.position = new Vector3(0f, 1f, 0f);

            var voidGo = InstantiateRequiredPrefab(VoidPrefabPath, "Prop_Trigger_Void");
            if (voidGo != null)
            {
                voidGo.transform.position = new Vector3(0f, -20f, 0f);
                voidGo.transform.localScale = new Vector3(200f, 1f, 200f);
            }

            var wsGo = new GameObject("WaveService");
            var waveService = wsGo.AddComponent<WaveService>();
            var wsSO = new SerializedObject(waveService);
            var killedEvent = AssetDatabase.LoadAssetAtPath<EnemyKilledEventChannelSO>(EnemyKilledEventPath);
            var startedEvent = AssetDatabase.LoadAssetAtPath<VoidEventChannelSO>(WaveStartedEventPath);
            var clearedEvent = AssetDatabase.LoadAssetAtPath<VoidEventChannelSO>(WaveClearedEventPath);
            var telegraphPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SpawnTelegraphPrefabPath);
            if (killedEvent != null)
                wsSO.FindProperty("_enemyKilledEvent").objectReferenceValue = killedEvent;
            if (startedEvent != null)
                wsSO.FindProperty("_waveStartedEvent").objectReferenceValue = startedEvent;
            if (clearedEvent != null)
                wsSO.FindProperty("_waveCompleteEvent").objectReferenceValue = clearedEvent;
            if (telegraphPrefab != null)
                wsSO.FindProperty("_spawnTelegraphPrefab").objectReferenceValue = telegraphPrefab;
            wsSO.ApplyModifiedPropertiesWithoutUndo();

            if (!EditorSceneManager.SaveScene(scene, TemplateScenePath))
            {
                Debug.LogError($"[ZoneSceneBuilder] Failed to save template scene at '{TemplateScenePath}'.");
                return;
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"<color=green>[ZoneSceneBuilder]</color> Created template scene: {TemplateScenePath}");
        }

        public static string BuildSceneForZone(GameObject zonePrefab, string outputScenePath, float tileSize)
        {
            if (zonePrefab == null)
            {
                Debug.LogError("[ZoneSceneBuilder] Cannot build scene: zonePrefab is null.");
                return null;
            }

            if (string.IsNullOrWhiteSpace(outputScenePath))
            {
                Debug.LogError("[ZoneSceneBuilder] Cannot build scene: outputScenePath is empty.");
                return null;
            }

            string normalizedPath = outputScenePath.Replace('\\', '/');
            EnsureTemplateSceneExists(forceRebuild: false);

            Scene scene = EditorSceneManager.OpenScene(TemplateScenePath, OpenSceneMode.Single);
            var zoneGo = (GameObject)PrefabUtility.InstantiatePrefab(zonePrefab);
            zoneGo.transform.position = Vector3.zero;
            zoneGo.transform.rotation = Quaternion.identity;

            var zone = zoneGo.GetComponent<Zone>();
            if (zone != null)
            {
                var player = Object.FindObjectOfType<PlayerController>();
                if (player != null && zone.EntryPoint != null)
                {
                    player.transform.position = zone.EntryPoint.position + Vector3.up * 0.5f;
                    player.transform.rotation = zone.EntryPoint.rotation;
                }

                if (zone.ExitPoint != null)
                {
                    var endGo = new GameObject("LevelEndTrigger");
                    endGo.transform.position = zone.ExitPoint.position + Vector3.up * 1.5f;
                    endGo.transform.rotation = zone.ExitPoint.rotation;

                    var box = endGo.AddComponent<BoxCollider>();
                    box.isTrigger = true;
                    float sizeXZ = Mathf.Max(2f, tileSize * 0.8f);
                    box.size = new Vector3(sizeXZ, 3f, sizeXZ);

                    var trigger = endGo.AddComponent<LevelEndTrigger>();
                    var victoryEvent = AssetDatabase.LoadAssetAtPath<VoidEventChannelSO>(VictoryEventPath);
                    if (victoryEvent != null)
                    {
                        var trigSO = new SerializedObject(trigger);
                        trigSO.FindProperty("_gameVictoryEvent").objectReferenceValue = victoryEvent;
                        trigSO.ApplyModifiedPropertiesWithoutUndo();
                    }
                    else
                    {
                        Debug.LogWarning($"[ZoneSceneBuilder] Missing Victory event asset at '{VictoryEventPath}'.");
                    }
                }
            }

            string outDir = Path.GetDirectoryName(normalizedPath);
            if (!string.IsNullOrWhiteSpace(outDir))
                Directory.CreateDirectory(outDir);

            if (!EditorSceneManager.SaveScene(scene, normalizedPath))
            {
                Debug.LogError($"[ZoneSceneBuilder] Failed to save scene at '{normalizedPath}'.");
                return null;
            }

            EnsureSceneInBuildSettings(normalizedPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"<color=green>[ZoneSceneBuilder]</color> Built playable scene: {normalizedPath}");
            return normalizedPath;
        }

        private static GameObject InstantiateRequiredPrefab(string assetPath, string label)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
            {
                Debug.LogError($"[ZoneSceneBuilder] Missing required {label} prefab at '{assetPath}'.");
                return null;
            }
            return (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        }

        private static void EnsureSceneInBuildSettings(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            for (int i = 0; i < scenes.Count; i++)
            {
                if (scenes[i].path.Equals(scenePath, System.StringComparison.OrdinalIgnoreCase))
                {
                    if (!scenes[i].enabled)
                    {
                        scenes[i].enabled = true;
                        EditorBuildSettings.scenes = scenes.ToArray();
                    }
                    return;
                }
            }

            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}

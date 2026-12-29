using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using DarkTowerTron.Core;
using DarkTowerTron.Core.AudioSystem;
using DarkTowerTron.Core.Data;
using DarkTowerTron.Core.Events;
using DarkTowerTron.Gameplay.Environment;
using DarkTowerTron.Gameplay.Environment.Blueprints;

namespace DarkTowerTron.Gameplay.Editor
{
    /// <summary>
    /// Generates modular Zone prefabs from JSON/ASCII <see cref="ZoneBlueprint"/> files.
    /// Usable from the Unity menu, EditMode tests, or headless Unity CLI batchmode.
    /// </summary>
    public static class ZoneBuilder
    {
        public const string DefaultBlueprintsFolder = "Assets/Data/Blueprints";
        public const string DefaultDemoBlueprint = "Assets/Data/Blueprints/BP_Arena_Demo.json";
        public const string PreviewOutputDir = "Logs/Blueprints";
        private const string FallbackWallMaterialPath = "Assets/Art/Materials/Environment/Mat_Grid_Wall.mat";
        private const string AnnouncementEventPath = "Assets/Data/Events/UI/Event_Announcement_Text.asset";
        private const string CountdownEventPath = "Assets/Data/Events/UI/Event_Countdown.asset";

        [MenuItem("Tools/DarkTowerTron/Build Zone From Blueprint...")]
        public static void MenuBuildSingle()
        {
            string absPath = EditorUtility.OpenFilePanel("Select Zone Blueprint JSON", DefaultBlueprintsFolder, "json");
            if (string.IsNullOrWhiteSpace(absPath)) return;

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string relPath = absPath.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase)
                ? absPath.Substring(projectRoot.Length + 1).Replace('\\', '/')
                : absPath;

            var prefab = BuildFromJsonPath(relPath, renderPreview: true, buildScene: true);
            if (prefab != null)
            {
                EditorGUIUtility.PingObject(prefab);
                Selection.activeObject = prefab;
            }
        }

        [MenuItem("Tools/DarkTowerTron/Rebuild All Zone Blueprints")]
        public static void MenuRebuildAll()
        {
            if (!Directory.Exists(DefaultBlueprintsFolder))
            {
                Debug.LogWarning($"[ZoneBuilder] Folder not found: {DefaultBlueprintsFolder}");
                return;
            }

            string[] files = Directory.GetFiles(DefaultBlueprintsFolder, "*.json", SearchOption.AllDirectories);
            int built = 0;
            foreach (string file in files)
            {
                string assetPath = file.Replace('\\', '/');
                if (BuildFromJsonPath(assetPath, renderPreview: false) != null)
                    built++;
            }

            Debug.Log($"<color=green>[ZoneBuilder]</color> Rebuilt {built}/{files.Length} blueprints.");
        }

        /// <summary>
        /// Unity CLI entrypoint:
        /// -executeMethod DarkTowerTron.Gameplay.Editor.ZoneBuilder.BuildFromCLI -blueprint Assets/Data/Blueprints/BP_Arena_Demo.json [-renderPreview]
        /// </summary>
        public static void BuildFromCLI()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            string blueprintPath = DefaultDemoBlueprint;
            bool renderPreview = false;
            bool rebuildTemplate = false;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Equals("-blueprint", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    blueprintPath = args[i + 1];
                    i++;
                }
                else if (args[i].Equals("-renderPreview", StringComparison.OrdinalIgnoreCase))
                {
                    renderPreview = true;
                }
                else if (args[i].Equals("-rebuildTemplate", StringComparison.OrdinalIgnoreCase))
                {
                    rebuildTemplate = true;
                }
            }

            if (rebuildTemplate)
            {
                ZoneSceneBuilder.EnsureTemplateSceneExists(forceRebuild: true);
            }

            Debug.Log($"[ZoneBuilder] CLI build starting: blueprint='{blueprintPath}', renderPreview={renderPreview}, rebuildTemplate={rebuildTemplate}");
            GameObject prefab = null;
            try
            {
                prefab = BuildFromJsonPath(blueprintPath, renderPreview, buildScene: true);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
            }

            bool ok = prefab != null;
            Debug.Log($"[ZoneBuilder] CLI build {(ok ? "SUCCEEDED" : "FAILED")}: '{blueprintPath}'");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(ok ? 0 : 1);
            }
        }

        public static GameObject BuildFromJsonPath(string jsonAssetPath, bool renderPreview = false, bool buildScene = false)
        {
            if (string.IsNullOrWhiteSpace(jsonAssetPath))
            {
                Debug.LogError("[ZoneBuilder] Blueprint path is empty.");
                return null;
            }

            string normalizedPath = jsonAssetPath.Replace('\\', '/');
            if (!File.Exists(normalizedPath))
            {
                Debug.LogError($"[ZoneBuilder] Blueprint file not found: {normalizedPath}");
                return null;
            }

            string json = File.ReadAllText(normalizedPath);
            ZoneBlueprint bp = ZoneBlueprint.FromJson(json);
            BlueprintValidationResult validation = ZoneBlueprintValidator.Validate(bp);

            foreach (string warn in validation.Warnings)
                Debug.LogWarning($"[ZoneBuilder] ({normalizedPath}) {warn}");

            if (!validation.IsValid)
            {
                foreach (string err in validation.Errors)
                    Debug.LogError($"[ZoneBuilder] ({normalizedPath}) {err}");
                return null;
            }

            if (string.IsNullOrWhiteSpace(bp.outputPrefabPath))
                bp.outputPrefabPath = $"Assets/Prefabs/Environment/Modules/Generated/Env_Gen_{bp.zoneId}.prefab";

            GameObject floorPrefab = LoadRequiredPrefab(bp.floorPrefabPath, "floorPrefabPath");
            GameObject cornerPrefab = validation.CornerTileCount > 0 ? LoadRequiredPrefab(bp.cornerPrefabPath, "cornerPrefabPath") : null;
            GameObject wallStraightPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(bp.wallStraightPrefabPath);
            GameObject wallCornerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(bp.wallCornerPrefabPath);
            GameObject gatePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(bp.gatePrefabPath);
            GameObject barrelPrefab = validation.BarrelCount > 0 ? LoadRequiredPrefab(bp.barrelPrefabPath, "barrelPrefabPath") : null;
            GameObject anchorPrefab = validation.AnchorCount > 0 ? LoadRequiredPrefab(bp.anchorPrefabPath, "anchorPrefabPath") : null;

            if (floorPrefab == null) return null;
            if (validation.CornerTileCount > 0 && cornerPrefab == null) return null;
            if (validation.BarrelCount > 0 && barrelPrefab == null) return null;
            if (validation.AnchorCount > 0 && anchorPrefab == null) return null;

            string prefabName = Path.GetFileNameWithoutExtension(bp.outputPrefabPath);
            GameObject root = new GameObject(prefabName);
            GameObject savedPrefab = null;

            try
            {
                Zone zone = root.AddComponent<Zone>();
                zone.zoneID = bp.zoneId;
                zone.tileSize = bp.tileSize;
                zone.southWallHeightScale = bp.southWallHeightScale;
                if (!string.IsNullOrWhiteSpace(bp.musicProfilePath))
                {
                    var music = AssetDatabase.LoadAssetAtPath<MusicProfileSO>(bp.musicProfilePath);
                    if (music != null)
                        zone.zoneMusicProfile = music;
                    else
                        Debug.LogWarning($"[ZoneBuilder] Missing MusicProfileSO at '{bp.musicProfilePath}'.");
                }
                zone.wallSet = new List<WallDefinition>();
                if (wallStraightPrefab != null)
                    zone.wallSet.Add(new WallDefinition { category = SocketCategory.Wall_Straight_5x5, prefab = wallStraightPrefab });
                if (wallCornerPrefab != null)
                    zone.wallSet.Add(new WallDefinition { category = SocketCategory.Wall_Diagonal_5x5, prefab = wallCornerPrefab });

                var rb = root.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.isKinematic = true;
                    rb.useGravity = false;
                }

                int rows = bp.grid.Length;
                int maxCols = 0;
                for (int r = 0; r < rows; r++)
                    if (bp.grid[r] != null && bp.grid[r].Length > maxCols)
                        maxCols = bp.grid[r].Length;

                var tileLookup = new Dictionary<Vector2Int, TileInfo>();
                var cellChars = new Dictionary<Vector2Int, char>();
                var gapCells = new HashSet<Vector2Int>();
                var spawnPoints = new List<Transform>();
                var gates = new List<ArenaGate>();

                Transform entryTransform = null;
                Transform exitTransform = null;
                Vector2Int entryCell = validation.EntryCell;
                Vector2Int exitCell = validation.ExitCell;

                Material pillarMaterial = AssetDatabase.LoadAssetAtPath<Material>(FallbackWallMaterialPath);
                int wallLayer = GameConstants.LAYER_WALL >= 0 ? GameConstants.LAYER_WALL : 0;

                int spawnIdx = 0;
                int pillarIdx = 0;
                int barrelIdx = 0;
                int anchorIdx = 0;

                for (int r = 0; r < rows; r++)
                {
                    string rowStr = bp.grid[r] ?? string.Empty;
                    for (int c = 0; c < rowStr.Length; c++)
                    {
                        char ch = rowStr[c];
                        Vector2Int cell = new Vector2Int(c, r);
                        Vector3 localPos = ZoneBlueprintValidator.CellToLocalPosition(r, c, rows, maxCols, bp.tileSize);

                        if (ZoneBlueprintValidator.IsGapChar(ch))
                        {
                            gapCells.Add(cell);
                            if (ch == 'V' && anchorPrefab != null)
                            {
                                anchorIdx++;
                                var anchor = (GameObject)PrefabUtility.InstantiatePrefab(anchorPrefab, root.transform);
                                anchor.name = $"Prop_Anchor_Void_{anchorIdx:00}";
                                anchor.transform.localPosition = localPos + new Vector3(0f, 1.2f, 0f);
                            }
                            continue;
                        }

                        if (!ZoneBlueprintValidator.IsFloorChar(ch)) continue;

                        cellChars[cell] = ch;

                        bool isCorner = ZoneBlueprintValidator.IsCornerChar(ch);
                        GameObject tileAsset = isCorner ? cornerPrefab : floorPrefab;
                        GameObject tileInstance = (GameObject)PrefabUtility.InstantiatePrefab(tileAsset, root.transform);
                        tileInstance.transform.localPosition = localPos;
                        tileInstance.transform.localRotation = isCorner
                            ? Quaternion.Euler(0f, GetCornerRotationY(ch), 0f)
                            : Quaternion.identity;
                        tileInstance.name = isCorner
                            ? $"Tile_Corner_{c}_{r}_{ch}"
                            : $"Tile_Floor_{c}_{r}";

                        TileInfo info = tileInstance.GetComponent<TileInfo>();
                        if (info != null)
                        {
                            if (info.sockets == null || info.sockets.Count == 0)
                                info.FindSockets();
                            tileLookup[cell] = info;
                        }

                        switch (ch)
                        {
                            case 'E':
                                {
                                    var entryGo = new GameObject("EntryPoint");
                                    entryGo.transform.SetParent(root.transform, false);
                                    entryGo.transform.localPosition = localPos + new Vector3(0f, 0.1f, 0f);
                                    var ps = entryGo.AddComponent<PlayerStart>();
                                    ps.spawnID = string.IsNullOrWhiteSpace(bp.entrySpawnId) ? $"{bp.zoneId}_Entry" : bp.entrySpawnId;
                                    entryTransform = entryGo.transform;
                                    break;
                                }
                            case 'X':
                                {
                                    var exitGo = new GameObject("ExitPoint");
                                    exitGo.transform.SetParent(root.transform, false);
                                    exitGo.transform.localPosition = localPos + new Vector3(0f, 0.1f, 0f);
                                    exitTransform = exitGo.transform;
                                    break;
                                }
                            case 'S':
                                {
                                    spawnIdx++;
                                    var spGo = new GameObject($"SpawnPoint_{spawnIdx:00}");
                                    spGo.transform.SetParent(root.transform, false);
                                    spGo.transform.localPosition = localPos + new Vector3(0f, 1.0f, 0f);
                                    spawnPoints.Add(spGo.transform);
                                    break;
                                }
                            case 'P':
                                {
                                    pillarIdx++;
                                    var pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                                    pillar.name = $"Cover_Pillar_{pillarIdx:00}";
                                    pillar.transform.SetParent(root.transform, false);
                                    pillar.transform.localPosition = localPos + new Vector3(0f, 1.5f, 0f);
                                    pillar.transform.localScale = new Vector3(bp.tileSize * 0.55f, 3.0f, bp.tileSize * 0.55f);
                                    pillar.layer = wallLayer;
                                    if (pillarMaterial != null)
                                    {
                                        var mr = pillar.GetComponent<MeshRenderer>();
                                        if (mr != null) mr.sharedMaterial = pillarMaterial;
                                    }
                                    break;
                                }
                            case 'B':
                                {
                                    barrelIdx++;
                                    var barrel = (GameObject)PrefabUtility.InstantiatePrefab(barrelPrefab, root.transform);
                                    barrel.name = $"Prop_Barrel_{barrelIdx:00}";
                                    barrel.transform.localPosition = localPos + new Vector3(0f, 1f, 0f);
                                    break;
                                }
                            case 'A':
                                {
                                    anchorIdx++;
                                    var anchor = (GameObject)PrefabUtility.InstantiatePrefab(anchorPrefab, root.transform);
                                    anchor.name = $"Prop_Anchor_{anchorIdx:00}";
                                    anchor.transform.localPosition = localPos + new Vector3(0f, 1f, 0f);
                                    break;
                                }
                        }
                    }
                }

                // Orient EntryPoint inward and ExitPoint outward
                Vector2Int entryOutDir = GetPreferredExteriorDirection(entryCell, cellChars, preferredFallback: new Vector2Int(0, -1));
                Vector2Int exitOutDir = GetPreferredExteriorDirection(exitCell, cellChars, preferredFallback: new Vector2Int(0, 1));

                if (entryTransform != null)
                {
                    Vector3 inward = new Vector3(-entryOutDir.x, 0f, -entryOutDir.y);
                    if (inward.sqrMagnitude > 0.01f)
                        entryTransform.localRotation = Quaternion.LookRotation(inward.normalized, Vector3.up);
                }

                if (exitTransform != null)
                {
                    Vector3 outward = new Vector3(exitOutDir.x, 0f, exitOutDir.y);
                    if (outward.sqrMagnitude > 0.01f)
                        exitTransform.localRotation = Quaternion.LookRotation(outward.normalized, Vector3.up);
                }

                // Open only the preferred exterior doorway socket on E and X (preserving side walls on protruding alcoves)
                OpenDoorwaySockets(entryCell, entryOutDir, tileLookup, cellChars, root.transform, openExterior: !bp.closeEntryBackWall);
                if (validation.HasExit)
                    OpenDoorwaySockets(exitCell, exitOutDir, tileLookup, cellChars, root.transform, openExterior: true);

                // Keep all tile edges facing Dash Gaps ('G') or Aerial Anchor chasms ('V') completely open (no blocking walls)
                if (gapCells.Count > 0)
                {
                    foreach (var kvp in tileLookup)
                    {
                        TileInfo tile = kvp.Value;
                        if (tile == null || tile.sockets == null) continue;
                        Vector3 tileLocal = root.transform.InverseTransformPoint(tile.transform.position);
                        foreach (var socket in tile.sockets)
                        {
                            if (socket == null || socket.category == SocketCategory.Wall_Diagonal_5x5) continue;
                            Vector3 dir = root.transform.InverseTransformPoint(socket.transform.position) - tileLocal;
                            Vector2Int neighborCell = kvp.Key + DirToGridDelta(dir);
                            if (gapCells.Contains(neighborCell))
                            {
                                socket.category = SocketCategory.Open_Connector;
                            }
                        }
                    }
                }

                // Place optional ArenaGates on Entry and Exit doorways when waves are configured
                bool hasWaves = bp.waveAssetPaths != null && bp.waveAssetPaths.Length > 0;
                if (hasWaves && gatePrefab != null)
                {
                    if (validation.HasEntry)
                    {
                        var entryGate = PlaceDoorGate(gatePrefab, root.transform, "Gate_Entry", entryCell, entryOutDir, rows, maxCols, bp.tileSize, cellChars);
                        if (entryGate != null)
                            gates.Add(entryGate);
                    }

                    if (validation.HasExit)
                    {
                        var exitGate = PlaceDoorGate(gatePrefab, root.transform, "Gate_Exit", exitCell, exitOutDir, rows, maxCols, bp.tileSize, cellChars);
                        if (exitGate != null)
                            gates.Add(exitGate);
                    }
                }

                if (bp.autoBakeWalls)
                    ZoneWallBaker.BakeWalls(zone, useUndo: false);

                // Compute Zone bounds from all floor/wall renderers & colliders
                Bounds localBounds = ComputeLocalBounds(root.transform, bp.tileSize);
                SerializedObject zoneSO = new SerializedObject(zone);
                zoneSO.FindProperty("_entryPoint").objectReferenceValue = entryTransform;
                zoneSO.FindProperty("_exitPoint").objectReferenceValue = exitTransform;
                zoneSO.FindProperty("_bounds").boundsValue = localBounds;
                zoneSO.ApplyModifiedPropertiesWithoutUndo();

                // Wire ArenaController + EncounterTrigger when waves are assigned
                if (hasWaves)
                {
                    var waves = new List<WaveDefinitionSO>();
                    foreach (string wavePath in bp.waveAssetPaths)
                    {
                        if (string.IsNullOrWhiteSpace(wavePath)) continue;
                        var wave = AssetDatabase.LoadAssetAtPath<WaveDefinitionSO>(wavePath);
                        if (wave == null)
                        {
                            Debug.LogError($"[ZoneBuilder] Missing WaveDefinitionSO at '{wavePath}'.");
                            return null;
                        }
                        waves.Add(wave);
                    }

                    if (waves.Count > 0)
                    {
                        var encGo = new GameObject("Encounter");
                        encGo.transform.SetParent(root.transform, false);
                        var controller = encGo.AddComponent<ArenaController>();

                        SerializedObject ctrlSO = new SerializedObject(controller);
                        SetObjectList(ctrlSO.FindProperty("_waves"), waves);
                        SetObjectList(ctrlSO.FindProperty("_spawnPoints"), spawnPoints);
                        SetObjectList(ctrlSO.FindProperty("_gates"), gates);
                        ctrlSO.FindProperty("_useCountdown").boolValue = true;
                        ctrlSO.FindProperty("_countdownDuration").floatValue = 1.5f;
                        var announceEvent = AssetDatabase.LoadAssetAtPath<StringEventChannelSO>(AnnouncementEventPath);
                        if (announceEvent != null)
                            ctrlSO.FindProperty("_announcementEvent").objectReferenceValue = announceEvent;
                        var countdownEvent = AssetDatabase.LoadAssetAtPath<StringEventChannelSO>(CountdownEventPath);
                        if (countdownEvent != null)
                            ctrlSO.FindProperty("_countdownEvent").objectReferenceValue = countdownEvent;
                        ctrlSO.ApplyModifiedPropertiesWithoutUndo();

                        var trigGo = new GameObject("EncounterTrigger");
                        trigGo.transform.SetParent(root.transform, false);
                        Bounds interiorBounds = ComputeInteriorBounds(cellChars, rows, maxCols, bp.tileSize, localBounds);
                        trigGo.transform.localPosition = new Vector3(interiorBounds.center.x, 1.5f, interiorBounds.center.z);
                        var box = trigGo.AddComponent<BoxCollider>();
                        box.isTrigger = true;
                        box.size = new Vector3(
                            Mathf.Max(bp.tileSize, interiorBounds.size.x - 3.0f),
                            3f,
                            Mathf.Max(bp.tileSize, interiorBounds.size.z - 3.0f));

                        var trigger = trigGo.AddComponent<EncounterTrigger>();
                        SerializedObject trigSO = new SerializedObject(trigger);
                        trigSO.FindProperty("_controller").objectReferenceValue = controller;
                        trigSO.FindProperty("_oneShot").boolValue = true;
                        trigSO.ApplyModifiedPropertiesWithoutUndo();
                    }
                }

                // Ensure destination folder exists and save prefab
                string outDir = Path.GetDirectoryName(bp.outputPrefabPath);
                if (!string.IsNullOrWhiteSpace(outDir))
                    Directory.CreateDirectory(outDir);

                PrefabUtility.SaveAsPrefabAsset(root, bp.outputPrefabPath, out bool saved);
                if (!saved)
                {
                    Debug.LogError($"[ZoneBuilder] Failed to save prefab at '{bp.outputPrefabPath}'.");
                    return null;
                }

                if (renderPreview)
                {
                    TryRenderTopDownPreview(root, localBounds, bp.zoneId);
                }

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log($"<color=green>[ZoneBuilder]</color> Built '{bp.zoneId}' -> {bp.outputPrefabPath}");
                savedPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(bp.outputPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }

            if (buildScene && savedPrefab != null && !string.IsNullOrWhiteSpace(bp.outputScenePath))
            {
                ZoneSceneBuilder.BuildSceneForZone(savedPrefab, bp.outputScenePath, bp.tileSize);
            }

            return savedPrefab;
        }

        private static GameObject LoadRequiredPrefab(string assetPath, string fieldName)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (prefab == null)
                Debug.LogError($"[ZoneBuilder] Required prefab '{fieldName}' missing at '{assetPath}'.");
            return prefab;
        }

        /// <summary>
        /// Corner tile rotation matching Tile_Floor_Corner_5x5.prefab (whose default bevel faces SW at rotY = 0).
        /// </summary>
        public static float GetCornerRotationY(char cornerChar)
        {
            switch (cornerChar)
            {
                case '1': return 90f;   // NW corner
                case '2': return 180f;  // NE corner
                case '3': return 0f;    // SW corner
                case '4': return 270f;  // SE corner
                default: return 0f;
            }
        }

        private static Vector2Int GetPreferredExteriorDirection(
            Vector2Int cell,
            Dictionary<Vector2Int, char> floorCells,
            Vector2Int preferredFallback)
        {
            // Grid coords: cell.x = col (+East/+X), cell.y = row (+South/-Z)
            // Returns world XZ grid delta (dx, dz) where +Z is North (row - 1)
            Vector2Int[] gridDeltas =
            {
                new Vector2Int(0, -1), // North (+Z)
                new Vector2Int(0, 1),  // South (-Z)
                new Vector2Int(1, 0),  // East (+X)
                new Vector2Int(-1, 0)  // West (-X)
            };

            foreach (var d in gridDeltas)
            {
                if (!floorCells.ContainsKey(cell + d))
                    return new Vector2Int(d.x, -d.y);
            }
            return preferredFallback;
        }

        private static ArenaGate PlaceDoorGate(
            GameObject gatePrefab,
            Transform parent,
            string gateName,
            Vector2Int cell,
            Vector2Int outDir,
            int rows,
            int maxCols,
            float tileSize,
            Dictionary<Vector2Int, char> floorCells)
        {
            Vector3 cellPos = ZoneBlueprintValidator.CellToLocalPosition(cell.y, cell.x, rows, maxCols, tileSize);
            Vector3 outward = new Vector3(outDir.x, 0f, outDir.y).normalized;
            int neighbors = CountCardinalNeighbors(cell, floorCells);
            // On protruding alcoves (1 neighbor), lock the inward edge so the E/X tile stays outside the combat box
            Vector3 gateOffset = neighbors == 1
                ? -outward * (tileSize * 0.5f)
                : outward * (tileSize * 0.5f);
            GameObject gateGo = (GameObject)PrefabUtility.InstantiatePrefab(gatePrefab, parent);
            gateGo.name = gateName;
            gateGo.transform.localPosition = cellPos + gateOffset;
            gateGo.transform.localRotation = Quaternion.LookRotation(outward, Vector3.up);
            return gateGo.GetComponent<ArenaGate>();
        }

        private static Bounds ComputeInteriorBounds(
            Dictionary<Vector2Int, char> floorCells,
            int rows,
            int maxCols,
            float tileSize,
            Bounds fallback)
        {
            bool hasInterior = false;
            float minX = 0f, maxX = 0f, minZ = 0f, maxZ = 0f;

            foreach (var kvp in floorCells)
            {
                if (kvp.Value == 'E' || kvp.Value == 'X') continue;
                Vector3 pos = ZoneBlueprintValidator.CellToLocalPosition(kvp.Key.y, kvp.Key.x, rows, maxCols, tileSize);
                if (!hasInterior)
                {
                    minX = maxX = pos.x;
                    minZ = maxZ = pos.z;
                    hasInterior = true;
                }
                else
                {
                    if (pos.x < minX) minX = pos.x;
                    if (pos.x > maxX) maxX = pos.x;
                    if (pos.z < minZ) minZ = pos.z;
                    if (pos.z > maxZ) maxZ = pos.z;
                }
            }

            if (!hasInterior) return fallback;

            var center = new Vector3((minX + maxX) * 0.5f, 0f, (minZ + maxZ) * 0.5f);
            var size = new Vector3((maxX - minX) + tileSize, 3f, (maxZ - minZ) + tileSize);
            return new Bounds(center, size);
        }

        private static int CountCardinalNeighbors(Vector2Int cell, Dictionary<Vector2Int, char> floorCells)
        {
            int count = 0;
            if (floorCells.ContainsKey(cell + new Vector2Int(0, -1))) count++;
            if (floorCells.ContainsKey(cell + new Vector2Int(0, 1))) count++;
            if (floorCells.ContainsKey(cell + new Vector2Int(1, 0))) count++;
            if (floorCells.ContainsKey(cell + new Vector2Int(-1, 0))) count++;
            return count;
        }

        private static void OpenDoorwaySockets(
            Vector2Int cell,
            Vector2Int outwardWorldDir,
            Dictionary<Vector2Int, TileInfo> tileLookup,
            Dictionary<Vector2Int, char> floorCells,
            Transform zoneRoot,
            bool openExterior = true)
        {
            Vector2Int outwardGridDelta = new Vector2Int(outwardWorldDir.x, -outwardWorldDir.y);

            if (openExterior && tileLookup.TryGetValue(cell, out TileInfo doorTile) && doorTile != null && doorTile.sockets != null)
            {
                Vector3 tileLocal = zoneRoot.InverseTransformPoint(doorTile.transform.position);
                foreach (var socket in doorTile.sockets)
                {
                    if (socket == null || socket.category == SocketCategory.Wall_Diagonal_5x5) continue;
                    Vector3 dir = zoneRoot.InverseTransformPoint(socket.transform.position) - tileLocal;
                    Vector2Int gridDir = DirToGridDelta(dir);
                    if (gridDir == outwardGridDelta && !floorCells.ContainsKey(cell + gridDir))
                    {
                        socket.category = SocketCategory.Open_Connector;
                    }
                }
            }

            // Also mark cardinal neighbors' opposite sockets facing this E/X tile as Open_Connector
            Vector2Int[] neighbors =
            {
                new Vector2Int(0, -1),
                new Vector2Int(0, 1),
                new Vector2Int(1, 0),
                new Vector2Int(-1, 0)
            };

            foreach (var offset in neighbors)
            {
                Vector2Int nCell = cell + offset;
                if (!tileLookup.TryGetValue(nCell, out TileInfo nTile) || nTile == null || nTile.sockets == null)
                    continue;

                Vector2Int dirBackToDoor = -offset;
                Vector3 nLocal = zoneRoot.InverseTransformPoint(nTile.transform.position);
                foreach (var socket in nTile.sockets)
                {
                    if (socket == null || socket.category == SocketCategory.Wall_Diagonal_5x5) continue;
                    Vector3 dir = zoneRoot.InverseTransformPoint(socket.transform.position) - nLocal;
                    if (DirToGridDelta(dir) == dirBackToDoor)
                    {
                        socket.category = SocketCategory.Open_Connector;
                    }
                }
            }
        }

        private static Vector2Int DirToGridDelta(Vector3 localDir)
        {
            // Grid delta: +x = East (+X), +y = South (-Z)
            if (Mathf.Abs(localDir.z) > Mathf.Abs(localDir.x))
                return new Vector2Int(0, localDir.z > 0f ? -1 : 1);
            return new Vector2Int(localDir.x > 0f ? 1 : -1, 0);
        }

        private static Bounds ComputeLocalBounds(Transform root, float tileSize)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            bool hasAny = false;
            Bounds bounds = new Bounds(Vector3.zero, new Vector3(tileSize, 5f, tileSize));
            foreach (var r in renderers)
            {
                if (r == null) continue;
                if (!hasAny)
                {
                    bounds = r.bounds;
                    hasAny = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }

            if (hasAny)
            {
                bounds.center = root.InverseTransformPoint(bounds.center);
            }
            return bounds;
        }

        private static void SetObjectList<T>(SerializedProperty prop, List<T> items) where T : UnityEngine.Object
        {
            if (prop == null) return;
            prop.ClearArray();
            for (int i = 0; i < items.Count; i++)
            {
                prop.InsertArrayElementAtIndex(i);
                prop.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
            }
        }

        private static void TryRenderTopDownPreview(GameObject root, Bounds localBounds, string zoneId)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Debug.Log("[ZoneBuilder] Skipping preview PNG capture (null graphics device).");
                return;
            }

            Directory.CreateDirectory(PreviewOutputDir);
            string outPath = Path.Combine(PreviewOutputDir, $"{zoneId}_preview.png");

            GameObject camGo = new GameObject("_ZonePreviewCam");
            GameObject lightGo = new GameObject("_ZonePreviewLight");
            RenderTexture rt = null;
            Texture2D tex = null;

            try
            {
                var light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1.4f;
                light.color = Color.white;
                lightGo.transform.rotation = Quaternion.Euler(55f, -35f, 0f);

                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                float halfMax = Mathf.Max(localBounds.extents.x, localBounds.extents.z) + 4f;
                cam.orthographicSize = Mathf.Max(10f, halfMax);
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.06f, 0.08f, 0.12f, 1f);
                cam.nearClipPlane = 0.5f;
                cam.farClipPlane = 120f;

                Vector3 centerWorld = root.transform.TransformPoint(localBounds.center);
                camGo.transform.position = centerWorld + new Vector3(0f, 45f, 0f);
                camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

                const int width = 1024;
                const int height = 1024;
                rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                RenderTexture prev = RenderTexture.active;
                cam.Render();
                RenderTexture.active = rt;

                tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();

                RenderTexture.active = prev;
                cam.targetTexture = null;

                File.WriteAllBytes(outPath, tex.EncodeToPNG());
                Debug.Log($"<color=cyan>[ZoneBuilder]</color> Saved top-down preview: {outPath}");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ZoneBuilder] Failed to render preview PNG: {ex.Message}");
            }
            finally
            {
                if (tex != null) UnityEngine.Object.DestroyImmediate(tex);
                if (rt != null)
                {
                    rt.Release();
                    UnityEngine.Object.DestroyImmediate(rt);
                }
                UnityEngine.Object.DestroyImmediate(camGo);
                UnityEngine.Object.DestroyImmediate(lightGo);
            }
        }
    }
}

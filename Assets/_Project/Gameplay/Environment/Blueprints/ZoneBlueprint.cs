using System;
using UnityEngine;

namespace DarkTowerTron.Gameplay.Environment.Blueprints
{
    /// <summary>
    /// Serializable JSON/ASCII blueprint defining a modular 5x5m Zone module.
    /// Grid row 0 is North (+Z); column 0 is West (-X).
    /// Legend:
    ///   '#' or ' ' : void (no floor)
    ///   '.'        : walkable floor tile
    ///   'E'        : entry floor tile + PlayerStart / EntryPoint (exactly 1 required)
    ///   'X'        : exit floor tile + ExitPoint / optional ArenaGate (0 or 1)
    ///   'S'        : floor tile + enemy spawn point
    ///   'P'        : floor tile + non-walkable cover pillar
    ///   'B'        : floor tile + explosive barrel prop
    ///   'A'        : floor tile + anchor crystal prop
    ///   'T'        : floor tile (reserved waypoint / trigger marker)
    ///   '1'..'4'   : chamfered corner floor tiles (1=NW, 2=NE, 3=SW, 4=SE)
    /// </summary>
    [Serializable]
    public class ZoneBlueprint
    {
        public const string DefaultFloorPrefab = "Assets/Prefabs/Environment/Tiles/Modular/Tile_Floor_Square_05x05_01.prefab";
        public const string DefaultCornerPrefab = "Assets/Prefabs/Environment/Tiles/Modular/Tile_Floor_Corner_5x5.prefab";
        public const string DefaultWallStraightPrefab = "Assets/Prefabs/Environment/Tiles/Modular/Tile_Wall_Straight_5x5.prefab";
        public const string DefaultWallCornerPrefab = "Assets/Prefabs/Environment/Tiles/Modular/Tile_Wall_Corner_External_5x5.prefab";
        public const string DefaultGatePrefab = "Assets/Prefabs/Environment/Props/Prop_Gate_Laser.prefab";
        public const string DefaultBarrelPrefab = "Assets/Prefabs/Environment/Props/Prop_Explosive_Barrel.prefab";
        public const string DefaultAnchorPrefab = "Assets/Prefabs/Environment/Props/Prop_Anchor_Crystal.prefab";

        public string zoneId;
        public float tileSize = 5f;
        public string outputPrefabPath;
        public string entrySpawnId;
        public string musicProfilePath;
        public string outputScenePath;

        public string floorPrefabPath = DefaultFloorPrefab;
        public string cornerPrefabPath = DefaultCornerPrefab;
        public string wallStraightPrefabPath = DefaultWallStraightPrefab;
        public string wallCornerPrefabPath = DefaultWallCornerPrefab;
        public string gatePrefabPath = DefaultGatePrefab;
        public string barrelPrefabPath = DefaultBarrelPrefab;
        public string anchorPrefabPath = DefaultAnchorPrefab;

        public string[] waveAssetPaths = Array.Empty<string>();
        public bool autoBakeWalls = true;
        public bool closeEntryBackWall = false;
        public float southWallHeightScale = 1f;
        public string[] grid = Array.Empty<string>();

        public static ZoneBlueprint FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            var bp = JsonUtility.FromJson<ZoneBlueprint>(json);
            if (bp == null)
                return null;

            bp.ApplyDefaults();
            return bp;
        }

        public void ApplyDefaults()
        {
            if (tileSize <= 0f) tileSize = 5f;
            if (southWallHeightScale <= 0f || southWallHeightScale > 1f) southWallHeightScale = 1f;
            if (string.IsNullOrWhiteSpace(floorPrefabPath)) floorPrefabPath = DefaultFloorPrefab;
            if (string.IsNullOrWhiteSpace(cornerPrefabPath)) cornerPrefabPath = DefaultCornerPrefab;
            if (string.IsNullOrWhiteSpace(wallStraightPrefabPath)) wallStraightPrefabPath = DefaultWallStraightPrefab;
            if (string.IsNullOrWhiteSpace(wallCornerPrefabPath)) wallCornerPrefabPath = DefaultWallCornerPrefab;
            if (string.IsNullOrWhiteSpace(gatePrefabPath)) gatePrefabPath = DefaultGatePrefab;
            if (string.IsNullOrWhiteSpace(barrelPrefabPath)) barrelPrefabPath = DefaultBarrelPrefab;
            if (string.IsNullOrWhiteSpace(anchorPrefabPath)) anchorPrefabPath = DefaultAnchorPrefab;
            if (waveAssetPaths == null) waveAssetPaths = Array.Empty<string>();
            if (grid == null) grid = Array.Empty<string>();
        }
    }
}

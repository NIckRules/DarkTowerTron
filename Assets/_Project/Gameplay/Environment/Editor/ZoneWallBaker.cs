using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using DarkTowerTron.Gameplay.Environment;

namespace DarkTowerTron.Gameplay.Editor
{
    /// <summary>
    /// Shared Editor utility for baking and clearing modular perimeter walls from
    /// <see cref="TileSocket"/> components inside a <see cref="Zone"/>.
    /// Uses Zone-local coordinates so baking works identically at origin or offset in a scene.
    /// </summary>
    public static class ZoneWallBaker
    {
        public static int BakeWalls(Zone zone, bool useUndo = false)
        {
            if (zone == null) return 0;

            ClearWalls(zone, useUndo);

            TileInfo[] tiles = zone.GetComponentsInChildren<TileInfo>(true);
            int globalWallCount = 0;
            float gridSize = zone.tileSize > 0f ? zone.tileSize : 5f;

            var tileMap = new Dictionary<Vector2Int, TileInfo>();
            foreach (var tile in tiles)
            {
                if (tile == null) continue;
                Vector2Int coord = GetLocalGridCoordinate(zone.transform, tile.transform.position, gridSize);
                if (!tileMap.ContainsKey(coord))
                    tileMap.Add(coord, tile);
            }

            foreach (var tile in tiles)
            {
                if (tile == null || tile.sockets == null) continue;

                Vector2Int myCoord = GetLocalGridCoordinate(zone.transform, tile.transform.position, gridSize);
                string tileID = $"T[{myCoord.x},{myCoord.y}]";
                Vector3 tileLocalPos = zone.transform.InverseTransformPoint(tile.transform.position);

                foreach (var socket in tile.sockets)
                {
                    if (socket == null) continue;

                    if (socket.category == SocketCategory.Open_Connector)
                    {
                        socket.isOccupied = false;
                        continue;
                    }

                    Vector3 socketLocalPos = zone.transform.InverseTransformPoint(socket.transform.position);
                    Vector3 dirVector = socketLocalPos - tileLocalPos;
                    Vector2Int direction = ComputeSocketDirection(dirVector, socket, zone.transform);

                    Vector2Int neighborCoord = myCoord + direction;
                    bool hasNeighbor = tileMap.ContainsKey(neighborCoord);

                    if (!hasNeighbor)
                    {
                        GameObject wallPrefab = socket.specificPrefabOverride != null
                            ? socket.specificPrefabOverride
                            : zone.GetWallPrefab(socket.category);

                        if (wallPrefab != null)
                        {
                            GameObject newWall = (GameObject)PrefabUtility.InstantiatePrefab(wallPrefab, zone.transform);
                            if (newWall != null)
                            {
                                newWall.transform.position = socket.transform.position;
                                newWall.transform.rotation = socket.transform.rotation;

                                if (zone.southWallHeightScale > 0f && zone.southWallHeightScale < 0.99f && direction.y < 0)
                                {
                                    Vector3 s = newWall.transform.localScale;
                                    newWall.transform.localScale = new Vector3(s.x, s.y * zone.southWallHeightScale, s.z);

                                    // Keep straight wall collision full height so bullets and hovering enemies cannot pass over the low parapet.
                                    if (newWall.TryGetComponent<BoxCollider>(out var box))
                                    {
                                        Vector3 size = box.size;
                                        Vector3 center = box.center;
                                        box.size = new Vector3(size.x, size.y / zone.southWallHeightScale, size.z);
                                        box.center = new Vector3(center.x, center.y / zone.southWallHeightScale, center.z);
                                    }
                                }

                                globalWallCount++;
                                string socketID = socket.name.Replace("Socket_", "");
                                newWall.name = $"Wall_{tileID}_{socketID}_{globalWallCount:000}";

                                if (useUndo)
                                    Undo.RegisterCreatedObjectUndo(newWall, "Bake Zone Wall");

                                socket.isOccupied = true;
                            }
                        }
                    }
                    else
                    {
                        socket.isOccupied = false;
                    }
                }
            }

            Debug.Log($"<color=green>[Zone]</color> Baked {globalWallCount} walls for '{zone.name}'.");
            return globalWallCount;
        }

        public static int ClearWalls(Zone zone, bool useUndo = false)
        {
            if (zone == null) return 0;

            int removed = 0;
            for (int i = zone.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = zone.transform.GetChild(i);
                if (child.name.StartsWith("Wall_"))
                {
                    if (useUndo)
                        Undo.DestroyObjectImmediate(child.gameObject);
                    else
                        Object.DestroyImmediate(child.gameObject);

                    removed++;
                }
            }
            return removed;
        }

        public static Vector2Int GetLocalGridCoordinate(Transform zoneRoot, Vector3 worldPos, float gridSize)
        {
            Vector3 localPos = zoneRoot != null ? zoneRoot.InverseTransformPoint(worldPos) : worldPos;
            return new Vector2Int(
                Mathf.RoundToInt(localPos.x / gridSize),
                Mathf.RoundToInt(localPos.z / gridSize)
            );
        }

        private static Vector2Int ComputeSocketDirection(Vector3 localDirVector, TileSocket socket, Transform zoneRoot)
        {
            // Diagonal corner sockets on Tile_Floor_Corner_5x5 sit at the tile center (0,0,0),
            // so derive the outward diagonal quadrant from socket rotation when dirVector is zero.
            if (socket.category == SocketCategory.Wall_Diagonal_5x5 && localDirVector.sqrMagnitude < 0.01f)
            {
                Quaternion localRot = Quaternion.Inverse(zoneRoot.rotation) * socket.transform.rotation;
                Vector3 diag = localRot * new Vector3(-1f, 0f, -1f);
                return new Vector2Int(diag.x >= 0f ? 1 : -1, diag.z >= 0f ? 1 : -1);
            }

            if (Mathf.Abs(localDirVector.x) > 1.5f && Mathf.Abs(localDirVector.z) > 1.5f)
            {
                return new Vector2Int(localDirVector.x > 0f ? 1 : -1, localDirVector.z > 0f ? 1 : -1);
            }

            if (Mathf.Abs(localDirVector.z) > Mathf.Abs(localDirVector.x))
                return new Vector2Int(0, localDirVector.z > 0f ? 1 : -1);

            return new Vector2Int(localDirVector.x > 0f ? 1 : -1, 0);
        }
    }
}

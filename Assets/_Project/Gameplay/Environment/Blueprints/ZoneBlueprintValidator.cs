using System.Collections.Generic;
using UnityEngine;

namespace DarkTowerTron.Gameplay.Environment.Blueprints
{
    public class BlueprintValidationResult
    {
        public readonly List<string> Errors = new List<string>();
        public readonly List<string> Warnings = new List<string>();

        public bool IsValid => Errors.Count == 0;
        public int FloorTileCount;
        public int CornerTileCount;
        public int SpawnCount;
        public int PillarCount;
        public int BarrelCount;
        public int AnchorCount;
        public bool HasEntry;
        public bool HasExit;
        public Vector2Int EntryCell;
        public Vector2Int ExitCell;
    }

    /// <summary>
    /// Pure C# validator for <see cref="ZoneBlueprint"/> grids.
    /// Row 0 is North (+Z); column 0 is West (-X).
    /// </summary>
    public static class ZoneBlueprintValidator
    {
        public static bool IsVoidChar(char c) => c == '#' || c == ' ';

        public static bool IsGapChar(char c) => c == 'G' || c == 'V';

        public static bool IsCornerChar(char c) => c == '1' || c == '2' || c == '3' || c == '4';

        public static bool IsFloorChar(char c)
        {
            switch (c)
            {
                case '.':
                case 'E':
                case 'X':
                case 'S':
                case 'P':
                case 'B':
                case 'A':
                case 'T':
                case '1':
                case '2':
                case '3':
                case '4':
                    return true;
                default:
                    return false;
            }
        }

        public static bool IsWalkableChar(char c) => IsFloorChar(c) && c != 'P';

        public static bool IsValidChar(char c) => IsVoidChar(c) || IsGapChar(c) || IsFloorChar(c);

        /// <summary>
        /// Converts a blueprint grid cell (row, col) to local Unity XZ coordinates
        /// centered around the grid midpoint, with row 0 at North (+Z) and col 0 at West (-X).
        /// </summary>
        public static Vector3 CellToLocalPosition(int row, int col, int rowCount, int colCount, float tileSize)
        {
            // Use integer division so every tile always snaps to an exact integer multiple of tileSize
            // (prevents banker's-rounding collisions in ZoneWallBaker on even-sized grids).
            int halfCols = colCount / 2;
            int halfRows = rowCount / 2;
            float x = (col - halfCols) * tileSize;
            float z = (halfRows - row) * tileSize;
            return new Vector3(x, 0f, z);
        }

        public static BlueprintValidationResult Validate(ZoneBlueprint blueprint)
        {
            var result = new BlueprintValidationResult();

            if (blueprint == null)
            {
                result.Errors.Add("Blueprint is null.");
                return result;
            }

            if (string.IsNullOrWhiteSpace(blueprint.zoneId))
                result.Errors.Add("zoneId must not be empty.");

            if (blueprint.tileSize <= 0f)
                result.Errors.Add($"tileSize must be > 0 (got {blueprint.tileSize}).");

            if (blueprint.grid == null || blueprint.grid.Length == 0)
            {
                result.Errors.Add("grid must contain at least one row.");
                return result;
            }

            int rows = blueprint.grid.Length;
            int maxCols = 0;
            for (int r = 0; r < rows; r++)
            {
                if (blueprint.grid[r] == null)
                {
                    result.Errors.Add($"grid[{r}] is null.");
                    continue;
                }
                if (blueprint.grid[r].Length > maxCols)
                    maxCols = blueprint.grid[r].Length;
            }

            if (maxCols == 0)
            {
                result.Errors.Add("grid rows must not all be empty.");
                return result;
            }

            int entryCount = 0;
            int exitCount = 0;
            var requiredReachable = new List<(Vector2Int cell, char symbol)>();

            for (int r = 0; r < rows; r++)
            {
                string rowStr = blueprint.grid[r] ?? string.Empty;
                if (rowStr.Length != maxCols)
                    result.Warnings.Add($"grid[{r}] length ({rowStr.Length}) differs from max width ({maxCols}); trailing cells treated as void.");

                for (int c = 0; c < rowStr.Length; c++)
                {
                    char ch = rowStr[c];
                    if (!IsValidChar(ch))
                    {
                        result.Errors.Add($"Unknown legend character '{ch}' at row {r}, col {c}.");
                        continue;
                    }

                    if (IsFloorChar(ch))
                        result.FloorTileCount++;

                    if (IsCornerChar(ch))
                        result.CornerTileCount++;

                    var cell = new Vector2Int(c, r);
                    switch (ch)
                    {
                        case 'E':
                            entryCount++;
                            result.HasEntry = true;
                            result.EntryCell = cell;
                            break;
                        case 'X':
                            exitCount++;
                            result.HasExit = true;
                            result.ExitCell = cell;
                            requiredReachable.Add((cell, ch));
                            break;
                        case 'S':
                            result.SpawnCount++;
                            requiredReachable.Add((cell, ch));
                            break;
                        case 'P':
                            result.PillarCount++;
                            break;
                        case 'B':
                            result.BarrelCount++;
                            requiredReachable.Add((cell, ch));
                            break;
                        case 'A':
                        case 'V':
                            result.AnchorCount++;
                            if (ch == 'A') requiredReachable.Add((cell, ch));
                            break;
                        case 'T':
                            requiredReachable.Add((cell, ch));
                            break;
                    }
                }
            }

            if (result.FloorTileCount == 0)
                result.Errors.Add("grid must contain at least one floor tile.");

            if (entryCount != 1)
                result.Errors.Add($"grid must contain exactly one entry 'E' tile (found {entryCount}).");

            if (exitCount > 1)
                result.Errors.Add($"grid may contain at most one exit 'X' tile (found {exitCount}).");

            if (entryCount == 1 && result.FloorTileCount > 0)
            {
                var visited = BfsWalkable(blueprint.grid, rows, maxCols, result.EntryCell);
                foreach (var (cell, symbol) in requiredReachable)
                {
                    if (!visited.Contains(cell))
                    {
                        result.Errors.Add($"Cell '{symbol}' at row {cell.y}, col {cell.x} is not reachable from entry 'E' (row {result.EntryCell.y}, col {result.EntryCell.x}).");
                    }
                }
            }

            return result;
        }

        private static HashSet<Vector2Int> BfsWalkable(string[] grid, int rows, int maxCols, Vector2Int start)
        {
            var visited = new HashSet<Vector2Int>();
            var queue = new Queue<Vector2Int>();
            visited.Add(start);
            queue.Enqueue(start);

            int[] dc = { 0, 1, 0, -1 };
            int[] dr = { -1, 0, 1, 0 };

            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                for (int i = 0; i < 4; i++)
                {
                    int nc = cur.x + dc[i];
                    int nr = cur.y + dr[i];
                    if (nr < 0 || nr >= rows || nc < 0 || nc >= maxCols)
                        continue;

                    var next = new Vector2Int(nc, nr);
                    if (visited.Contains(next))
                        continue;

                    string rowStr = grid[nr] ?? string.Empty;
                    if (nc >= rowStr.Length)
                        continue;

                    if (IsWalkableChar(rowStr[nc]))
                    {
                        visited.Add(next);
                        queue.Enqueue(next);
                    }
                    else if (IsGapChar(rowStr[nc]))
                    {
                        // Allow jumping straight across a single-tile Dash Gap ('G') or Aerial Anchor chasm ('V')
                        int jc = nc + dc[i];
                        int jr = nr + dr[i];
                        if (jr < 0 || jr >= rows || jc < 0 || jc >= maxCols)
                            continue;

                        var land = new Vector2Int(jc, jr);
                        if (visited.Contains(land))
                            continue;

                        string landRow = grid[jr] ?? string.Empty;
                        if (jc >= landRow.Length || !IsWalkableChar(landRow[jc]))
                            continue;

                        visited.Add(land);
                        queue.Enqueue(land);
                    }
                }
            }

            return visited;
        }
    }
}

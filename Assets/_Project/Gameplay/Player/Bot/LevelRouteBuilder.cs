using System.Collections.Generic;
using UnityEngine;
using DarkTowerTron.Gameplay.Environment;

namespace DarkTowerTron.Gameplay.Player.Bot
{
    public static class LevelRouteBuilder
    {
        public static List<Vector3> BuildRoute(Vector3 startPosition, float minSpacing = 2.5f)
        {
            var candidates = new List<Vector3>();

            // Collect encounter trigger positions
            var triggers = Object.FindObjectsOfType<EncounterTrigger>();
            for (int i = 0; i < triggers.Length; i++)
            {
                if (triggers[i] != null)
                {
                    candidates.Add(triggers[i].transform.position);
                }
            }

            // Collect zone waypoints (entry, center, exit)
            var zones = Object.FindObjectsOfType<Zone>();
            for (int i = 0; i < zones.Length; i++)
            {
                var z = zones[i];
                if (z == null) continue;

                if (z.EntryPoint != null) candidates.Add(z.EntryPoint.position);
                candidates.Add(z.transform.position + z.Bounds.center);
                if (z.ExitPoint != null) candidates.Add(z.ExitPoint.position);
            }

            // Hold LevelEndTrigger separately so it is always appended last
            LevelEndTrigger endTrigger = Object.FindObjectOfType<LevelEndTrigger>();
            bool hasEnd = endTrigger != null;
            Vector3 endPos = hasEnd ? endTrigger.transform.position : Vector3.zero;

            // Filter points too close to start and deduplicate on XZ plane
            var filtered = new List<Vector3>();
            float minSpacingSqr = minSpacing * minSpacing;

            for (int i = 0; i < candidates.Count; i++)
            {
                Vector3 c = candidates[i];
                if (HorizontalDistSqr(c, startPosition) < minSpacingSqr) continue;
                if (hasEnd && HorizontalDistSqr(c, endPos) < minSpacingSqr) continue;

                bool duplicate = false;
                for (int j = 0; j < filtered.Count; j++)
                {
                    if (HorizontalDistSqr(c, filtered[j]) < minSpacingSqr)
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (!duplicate) filtered.Add(c);
            }

            // Greedy nearest-neighbor ordering starting from startPosition
            var ordered = new List<Vector3>(filtered.Count + (hasEnd ? 1 : 0));
            Vector3 cursor = startPosition;
            while (filtered.Count > 0)
            {
                int bestIdx = 0;
                float bestDistSqr = HorizontalDistSqr(cursor, filtered[0]);
                for (int i = 1; i < filtered.Count; i++)
                {
                    float d = HorizontalDistSqr(cursor, filtered[i]);
                    if (d < bestDistSqr)
                    {
                        bestDistSqr = d;
                        bestIdx = i;
                    }
                }

                Vector3 next = filtered[bestIdx];
                ordered.Add(next);
                cursor = next;
                filtered.RemoveAt(bestIdx);
            }

            if (hasEnd)
            {
                ordered.Add(endPos);
            }

            return ordered;
        }

        private static float HorizontalDistSqr(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }
    }
}

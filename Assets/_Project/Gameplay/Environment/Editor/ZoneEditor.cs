using UnityEngine;
using UnityEditor;
using DarkTowerTron.Gameplay.Editor;
using DarkTowerTron.Gameplay.Environment;

[CustomEditor(typeof(Zone))]
public class ZoneEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        Zone zone = (Zone)target;

        GUILayout.Space(20);
        GUILayout.Label("Level Tools", EditorStyles.boldLabel);

        if (GUILayout.Button("Snap Tiles to Grid"))
        {
            Undo.RecordObject(zone.transform, "Snap Tiles");
            zone.SnapTiles();
        }

        GUILayout.BeginHorizontal();

        if (GUILayout.Button("Bake Walls"))
        {
            ZoneWallBaker.BakeWalls(zone, useUndo: true);
        }

        if (GUILayout.Button("Clear Walls"))
        {
            ZoneWallBaker.ClearWalls(zone, useUndo: true);
        }

        GUILayout.EndHorizontal();
    }
}
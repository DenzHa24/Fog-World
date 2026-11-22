using FogWorld.Enemies;
using UnityEditor;
using UnityEngine;

namespace FogWorld.EditorTools
{
    /// <summary>
    /// Scene-view handles for a WaypointPath: drag waypoints, and drag Bezier handles where a segment is Bezier.
    /// Also adds an "Add Waypoint" button that places a new waypoint after the last one.
    /// </summary>
    [CustomEditor(typeof(WaypointPath))]
    public class WaypointPathEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var path = (WaypointPath)target;
            EditorGUILayout.HelpBox("Waypoints are the child objects with a Waypoint component, in hierarchy order. " +
                                    "The path always loops. Set each segment's shape on the waypoint it starts from.", MessageType.Info);
            if (GUILayout.Button("Add Waypoint")) AddWaypoint(path);
        }

        static void AddWaypoint(WaypointPath path)
        {
            var waypoints = path.GetWaypoints();
            Vector3 position = waypoints.Count > 0 ? waypoints[waypoints.Count - 1].transform.position + Vector3.right * 2f : path.transform.position;
            var go = new GameObject($"Waypoint {waypoints.Count + 1}");
            Undo.RegisterCreatedObjectUndo(go, "Add Waypoint");
            go.transform.SetParent(path.transform, false);
            go.transform.position = position;
            go.AddComponent<Waypoint>();
            Selection.activeGameObject = path.gameObject;
        }

        void OnSceneGUI()
        {
            var path = (WaypointPath)target;
            var waypoints = path.GetWaypoints();
            for (int i = 0; i < waypoints.Count; i++)
            {
                Waypoint w = waypoints[i];
                Waypoint previous = waypoints[(i - 1 + waypoints.Count) % waypoints.Count];
                Vector3 position = w.transform.position;
                float size = HandleUtility.GetHandleSize(position) * 0.08f;

                EditorGUI.BeginChangeCheck();
                Handles.color = path.gizmoColor;
                Vector3 moved = Handles.FreeMoveHandle(position, size, Vector3.zero, Handles.DotHandleCap);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(w.transform, "Move Waypoint");
                    w.transform.position = new Vector3(moved.x, moved.y, position.z);
                }

                if (w.shape == SegmentShape.Bezier) BezierHandle(w, position, ref w.handleOut, "Move Bezier Handle");
                if (previous.shape == SegmentShape.Bezier) BezierHandle(w, position, ref w.handleIn, "Move Bezier Handle");
            }
        }

        static void BezierHandle(Waypoint w, Vector3 origin, ref Vector2 offset, string undoName)
        {
            Vector3 handle = origin + (Vector3)offset;
            Handles.color = new Color(1f, 0.8f, 0.3f);
            Handles.DrawDottedLine(origin, handle, 3f);
            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.FreeMoveHandle(handle, HandleUtility.GetHandleSize(handle) * 0.06f, Vector3.zero, Handles.CircleHandleCap);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(w, undoName);
                offset = moved - origin;
            }
        }
    }
}

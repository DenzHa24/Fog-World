using FogWorld.World;
using UnityEditor;
using UnityEngine;

namespace FogWorld.Tutorial.EditorTools
{
    /// <summary>
    /// Room inspector with a one-click "Record Shadow" button: enters play mode with the recorder on for that
    /// session only, starting at this room's Spawn Point. Stop play mode when done and the clip is assigned
    /// automatically (ShadowClipAssigner). The rest of the inspector is Unity's default.
    /// </summary>
    [CustomEditor(typeof(Room))]
    class RoomShadowInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            if (targets.Length != 1) return;

            var room = (Room)target;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Shadow Recording", EditorStyles.boldLabel);

            if (room.shadowClip != null)
            {
                var clip = room.shadowClip;
                string exit = clip.exitTime >= 0f ? $"exits at {clip.exitTime:0.0} s" : "never exits";
                EditorGUILayout.HelpBox($"{clip.Duration:0.0} s, {clip.frames.Count} frames, {clip.shots.Count} shots, {exit}.", MessageType.None);
            }
            if (room.tutorialShadow && !room.HasShadow)
                EditorGUILayout.HelpBox(room.spawnPoint == null ? "Tutorial Shadow is on but this room has no Spawn Point." : "Tutorial Shadow is on but there's no clip yet. Record one below.", MessageType.Warning);
            else if (!room.tutorialShadow && room.shadowClip != null)
                EditorGUILayout.HelpBox("Has a clip, but Tutorial Shadow is off, so no shadow plays.", MessageType.Info);

            // A level scene played on its own brings in the main scene, player and recorder included (RoomStandalonePlay).
            bool hasRecorder = Object.FindAnyObjectByType<ShadowRecorder>(FindObjectsInactive.Include) != null
                               || ActiveSceneIsRoomScene();
            if (!hasRecorder)
                EditorGUILayout.HelpBox("Add a Shadow Recorder to the Player to record, or make this room's level scene the active scene.", MessageType.Warning);

            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || !hasRecorder || room.spawnPoint == null))
            {
                string label = room.shadowClip != null ? "Re-record Shadow" : "Record Shadow";
                if (GUILayout.Button(label, GUILayout.Height(26)))
                {
                    SessionState.SetString(ShadowRecorder.RecordRoomKey, $"{room.gameObject.scene.path}|{room.name}");
                    EditorApplication.isPlaying = true;
                }
            }
            EditorGUILayout.LabelField("Play the room, walk out, then stop play mode. H restarts, R resets the room.", EditorStyles.miniLabel);
        }

        // Same test RoomStandalonePlay uses to decide whether to load the main scene.
        static bool ActiveSceneIsRoomScene()
        {
            foreach (var root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                var sceneRoot = root.GetComponentInChildren<RoomSceneRoot>(true);
                if (sceneRoot != null && sceneRoot.roomData != null) return true;
            }
            return false;
        }
    }
}

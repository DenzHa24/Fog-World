using System.Collections.Generic;
using FogWorld.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FogWorld.Tutorial.EditorTools
{
    /// <summary>
    /// Puts clips recorded by ShadowRecorder into their rooms' Shadow Clip slots once play mode ends
    /// (scene changes made in play mode are lost, so this has to happen back in edit mode).
    /// Rooms are found by scene path + room name, so each section's rooms are matched only within that section.
    /// A take whose scene isn't open stays queued and is assigned when that scene is opened.
    /// The scene is marked modified but never saved here.
    /// </summary>
    [InitializeOnLoad]
    static class ShadowClipAssigner
    {
        static ShadowClipAssigner()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorSceneManager.sceneOpened += (_, _) => AssignPending();
            // Also catch takes left over from before a script reload.
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode) AssignPending();
            };
        }

        static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode) return;
            // A Record Shadow button session lasts one play session only.
            SessionState.EraseString(ShadowRecorder.RecordRoomKey);
            AssignPending();
        }

        /// <summary>Assigns every queued take whose scene is open; keeps the rest queued.</summary>
        public static void AssignPending()
        {
            var pending = ShadowRecorder.LoadPending();
            if (pending.items.Count == 0) return;

            var stillWaiting = new ShadowRecorder.PendingClipList();
            foreach (var item in pending.items)
            {
                Scene scene = SceneManager.GetSceneByPath(item.scenePath);
                if (!scene.IsValid() || !scene.isLoaded)
                {
                    stillWaiting.items.Add(item); // That section isn't open; try again when it is.
                    continue;
                }

                var clip = AssetDatabase.LoadAssetAtPath<ShadowClip>(item.assetPath);
                if (clip == null)
                {
                    Debug.LogWarning($"[Fog World] Recorded shadow clip is missing: {item.assetPath}");
                    continue;
                }

                var matches = FindRooms(scene, item.roomName);
                if (matches.Count == 0)
                {
                    Debug.LogWarning($"[Fog World] No room named \"{item.roomName}\" in {scene.name} for {item.assetPath}. Assign it by hand.", clip);
                    continue;
                }
                if (matches.Count > 1)
                {
                    // Don't guess which one was meant.
                    Debug.LogWarning($"[Fog World] {scene.name} has {matches.Count} rooms named \"{item.roomName}\". Rename them so each is unique, then assign {item.assetPath} by hand.", clip);
                    continue;
                }

                Room room = matches[0];
                var serialized = new SerializedObject(room);
                var slot = serialized.FindProperty(nameof(Room.shadowClip));
                var enabled = serialized.FindProperty(nameof(Room.tutorialShadow));
                // Re-recording overwrites the asset in place.
                if (slot.objectReferenceValue == clip && enabled.boolValue) continue;
                slot.objectReferenceValue = clip;
                enabled.boolValue = true; // Recording a room's shadow means it should play.
                serialized.ApplyModifiedProperties(); // Registers an undo step.
                EditorSceneManager.MarkSceneDirty(scene);
                Debug.Log($"[Fog World] Assigned {clip.name} to {room.name}. Save the scene to keep it.", room);
            }

            if (stillWaiting.items.Count == 0) ShadowRecorder.ClearPending();
            else SessionState.SetString(ShadowRecorder.PendingKey, JsonUtility.ToJson(stillWaiting));
        }

        static List<Room> FindRooms(Scene scene, string roomName)
        {
            var found = new List<Room>();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var room in root.GetComponentsInChildren<Room>(true))
                    if (room.name == roomName) found.Add(room);
            return found;
        }
    }
}

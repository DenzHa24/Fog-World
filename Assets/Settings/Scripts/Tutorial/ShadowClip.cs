using System;
using System.Collections.Generic;
using FogWorld.Weapons;
using UnityEngine;

namespace FogWorld.Tutorial
{
    /// <summary>
    /// One recorded run through a tutorial room, replayed by a TutorialShadow.
    /// All positions are relative to the room's Spawn Point, so moving the room (or its spawn point)
    /// doesn't break the clip. Clips are made by ShadowRecorder in play mode and saved to
    /// Assets/Tutorial/ShadowClips/; ShadowClipAssigner then puts each one in its room's clip slot.
    /// </summary>
    [CreateAssetMenu(menuName = "Fog World/Shadow Clip", fileName = "NewShadowClip")]
    public class ShadowClip : ScriptableObject
    {
        /// <summary>One sample of the recorded player's state.</summary>
        [Serializable]
        public struct Frame
        {
            [Tooltip("Seconds since the start of the take.")]
            public float time;
            [Tooltip("Player position relative to the room's Spawn Point.")]
            public Vector2 position;
            [Tooltip("Body sprite's flipX at this moment.")]
            public bool flipX;
            [Tooltip("Aim angle in degrees (0 = right, counter-clockwise).")]
            public float aimAngle;
            [Tooltip("Index into Weapons of the gun held, or -1 for none.")]
            public int weapon;
            [Tooltip("Grappling hook out (flying, attached or coming back) at this moment.")]
            public bool hookOut;
            [Tooltip("Hook head position relative to the room's Spawn Point. Only used when Hook Out is ticked.")]
            public Vector2 hookHead;
        }

        /// <summary>One recorded trigger pull (all pellets of a shotgun blast share one Shot).</summary>
        [Serializable]
        public struct Shot
        {
            [Tooltip("Seconds since the start of the take.")]
            public float time;
            [Tooltip("Muzzle position relative to the room's Spawn Point.")]
            public Vector2 muzzle;
            [Tooltip("Aim angle in degrees at the moment of firing.")]
            public float aimAngle;
            [Tooltip("Index into Weapons of the gun fired.")]
            public int weapon;
        }

        [Tooltip("Path of the scene (section) the room lives in. Lets the same room name exist in different sections.")]
        public string scenePath;
        [Tooltip("Name of the room GameObject this clip was recorded in.")]
        public string roomName;
        [Tooltip("Samples per second the take was recorded at.")]
        public float sampleRate = 30f;
        [Tooltip("Clip time when the recorded player first left the room's bounds; -1 if they never did.")]
        public float exitTime = -1f;
        [Tooltip("Every weapon held during the take. Frames and shots refer to these by index.")]
        public List<WeaponData> weapons = new List<WeaponData>();
        [Tooltip("Recorded samples, in time order.")]
        public List<Frame> frames = new List<Frame>();
        [Tooltip("Recorded shots, in time order.")]
        public List<Shot> shots = new List<Shot>();

        /// <summary>Length of the clip in seconds (time of the last sample).</summary>
        public float Duration => frames.Count > 0 ? frames[^1].time : 0f;

        /// <summary>A clip needs at least two samples to interpolate between.</summary>
        public bool IsPlayable => frames != null && frames.Count > 1;
    }
}

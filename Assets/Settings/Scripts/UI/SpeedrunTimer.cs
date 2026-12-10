using System;
using FogWorld.World;
using UnityEngine;
using UnityEngine.UI;

namespace FogWorld.UI
{
    /// <summary>
    /// Run time on the HUD, turned on in the settings menu. Starts when the HUD first appears (Start is pressed) and
    /// stops on reaching the last level. Real time, so slow motion doesn't help a run, but paused time isn't counted.
    /// It keeps counting while hidden, so turning it on mid-run shows the right time.
    /// </summary>
    public class SpeedrunTimer : MonoBehaviour
    {
        const string ShownKey = "SpeedrunTimerShown";
        // shortcut: the run ends on entering this scene; stop it on the boss's death instead once there is a boss.
        const string LastLevel = "Level_Boss";

        static readonly Color FinishedColor = new Color(1f, 0.85f, 0.3f);

        /// <summary>Whether the player wants to see the timer. Remembered between sessions.</summary>
        public static bool Shown
        {
            get => PlayerPrefs.GetInt(ShownKey, 0) == 1;
            set => PlayerPrefs.SetInt(ShownKey, value ? 1 : 0);
        }

        Text text;
        double seconds;
        bool finished;

        void Awake() => text = GetComponent<Text>();

        void Update()
        {
            if (!finished && !PauseMenu.isPaused)
            {
                seconds += Time.unscaledDeltaTime;
                Room room = RoomStreamManager.Instance != null ? RoomStreamManager.Instance.CurrentRoom : null;
                if (room != null && room.gameObject.scene.name == LastLevel)
                {
                    finished = true;
                    text.color = FinishedColor;
                }
            }

            text.enabled = Shown;
            if (text.enabled) text.text = Format(seconds);
        }

        /// <summary>1:05.32, or 1:01:05.32 from an hour up.</summary>
        public static string Format(double seconds)
        {
            var time = TimeSpan.FromSeconds(seconds);
            return time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss\.ff" : @"m\:ss\.ff");
        }
    }
}

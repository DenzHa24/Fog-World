using UnityEngine;

namespace FogWorld.UI
{
    /// <summary>Slows the game while a hold-to-open menu (weapon wheel, map) is up. Only one may be open at a time.</summary>
    public static class SlowMotion
    {
        static float normalFixedDeltaTime; // The physics step at normal speed, restored on Stop.

        public static void Start(float timeScale)
        {
            // fixedDeltaTime is scaled too: physics normally steps every 0.02 s of GAME time,
            // so at 0.2x speed it would only step every 0.1 s of real time and look choppy.
            // Scaling it keeps physics updates just as frequent in real time.
            normalFixedDeltaTime = Time.fixedDeltaTime;
            Time.timeScale = timeScale;
            Time.fixedDeltaTime = normalFixedDeltaTime * timeScale;
        }

        public static void Stop()
        {
            Time.timeScale = PauseMenu.isPaused ? 0f : 1f; // Closing because the game paused mustn't unpause it.
            Time.fixedDeltaTime = normalFixedDeltaTime;
        }
    }
}

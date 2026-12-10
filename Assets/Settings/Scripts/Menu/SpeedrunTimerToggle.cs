using FogWorld.UI;
using TMPro;
using UnityEngine;

/// <summary>Settings button that shows or hides the speedrun timer.</summary>
public class SpeedrunTimerToggle : MonoBehaviour
{
    public TMP_Text label;

    private void OnEnable() => RefreshLabel();

    public void Toggle()
    {
        SpeedrunTimer.Shown = !SpeedrunTimer.Shown;
        RefreshLabel();
    }

    private void RefreshLabel() => label.text = SpeedrunTimer.Shown ? "Timer: On" : "Timer: Off";
}

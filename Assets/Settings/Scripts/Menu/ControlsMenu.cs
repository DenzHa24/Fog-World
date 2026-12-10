using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(TextMeshProUGUI))]
public class ControlsDisplay : MonoBehaviour
{
    [SerializeField] private InputActionAsset inputActions;
    [SerializeField] private string keyboardControlScheme = "Keyboard&Mouse";

    private void Start()
    {
        UpdateControlsText();
    }

    public void UpdateControlsText()
    {
        TextMeshProUGUI text = GetComponent<TextMeshProUGUI>();
        StringBuilder sb = new StringBuilder();

        foreach (InputActionMap map in inputActions.actionMaps)
        {
            sb.AppendLine($"<b>=== {map.name} ===</b>");

            foreach (InputAction action in map.actions)
            {
                if (action.name is
                    "Sprint" or
                    "Point" or
                    "Submit" or
                    "Cancel" or
                    "ScrollWheel" or
                    "RightClick" or
                    "MiddleClick")
                {
                    continue;
                }

                string bindingText = "";

                foreach (InputBinding binding in action.bindings)
                {
                    if (string.IsNullOrEmpty(binding.groups) ||
                        !binding.groups.Contains(keyboardControlScheme))
                    {
                        continue;
                    }

                    if (binding.isComposite)
                    {
                        bindingText = "W → Up, A → Left, S → Down, D → Right";
                        break;
                    }

                    if (binding.isPartOfComposite)
                        continue;

                    bindingText = binding.ToDisplayString();
                    break;
                }

                if (string.IsNullOrEmpty(bindingText))
                    continue;

                bindingText = bindingText switch
                {
                    "Delta" => "Mouse",
                    "Position" => "Mouse Position",
                    "Left Button" => "LMB",
                    "Right Button" => "RMB",
                    "Middle Button" => "MMB",
                    "Left Shift" => "Shift",
                    "Left Ctrl" => "Ctrl",
                    "Left Alt" => "Alt",
                    _ => bindingText
                };

                if (action.name == "Look")
                    bindingText = "Mouse";

                sb.AppendLine($"{action.name}: {bindingText}");
            }

            if (map.name == "Player")
            {
                sb.AppendLine("Weapon Wheel: RMB");
            }

            sb.AppendLine();
        }

        text.text = sb.ToString();
    }
}
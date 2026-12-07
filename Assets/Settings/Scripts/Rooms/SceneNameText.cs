using TMPro;
using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(TMP_Text))]
public class LevelNameText : MonoBehaviour
{
    private TMP_Text textComponent;

    private void OnEnable()
    {
        UpdateText();
    }

    private void OnValidate()
    {
        UpdateText();
    }

    private void UpdateText()
    {
        if (textComponent == null)
            textComponent = GetComponent<TMP_Text>();

        textComponent.text = gameObject.scene.name;
    }
}
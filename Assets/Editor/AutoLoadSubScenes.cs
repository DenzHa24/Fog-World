using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class AutoLoadLevelScenes
{
    private const string MainSceneName = "Test main";

    private static readonly string[] LevelPrefixes =
    {
        "Level_"
    };

    static AutoLoadLevelScenes()
    {
        EditorSceneManager.sceneOpened += OnSceneOpened;
    }

    private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        // Trigger only when "Test Main" is opened as a single scene
        if (scene.name != MainSceneName || mode != OpenSceneMode.Single)
            return;

        string[] sceneGuids = AssetDatabase.FindAssets("t:Scene");

        var levelPaths = sceneGuids
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(path =>
            {
                string sceneName = System.IO.Path.GetFileNameWithoutExtension(path);

                return LevelPrefixes.Any(prefix =>
                    sceneName.StartsWith(prefix));
            })
            .OrderBy(path => path);

        foreach (string path in levelPaths)
        {
            EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        }

        // Keep "Test Main" as the Active Scene
        EditorSceneManager.SetActiveScene(scene);
    }
}
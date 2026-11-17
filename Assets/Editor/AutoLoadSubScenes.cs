using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class AutoLoadLevelScenes
{
    private const string MainSceneName = "Test main";
    private const string LevelPrefix = "Level_";

    static AutoLoadLevelScenes()
    {
        EditorSceneManager.sceneOpened += OnSceneOpened;
    }

    private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        // Trigger only when "Test Main" is opened as a single scene
        if (scene.name == MainSceneName && mode == OpenSceneMode.Single)
        {
            // Find all scene assets in the project whose name starts with "Level"
            string[] sceneGuids = AssetDatabase.FindAssets($"{LevelPrefix} t:Scene");

            var levelPaths = sceneGuids
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => System.IO.Path.GetFileNameWithoutExtension(path).StartsWith(LevelPrefix))
                .OrderBy(path => path); // Ensures Level_1 loads before Level_2, etc.

            foreach (string path in levelPaths)
            {
                EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            }

            // Keep "Test Main" as the Active Scene for lighting and navmesh settings
            EditorSceneManager.SetActiveScene(scene);
        }
    }
}
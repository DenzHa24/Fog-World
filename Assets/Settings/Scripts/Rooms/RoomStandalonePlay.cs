using FogWorld.Player;
using FogWorld.World;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Lets a room scene (Level_X) be played on its own: open just that scene and press Play.
///
/// Room scenes hold only their level, so on their own there's no player, camera, HUD or fog. When the game starts
/// with a room scene active and no main scene loaded, this loads the main scene alongside it. The player and every
/// other system then come from the main scene, as they do in the full game, so there's only ever one player.
/// RoomStreamManager starts streaming from the played room (see StartRoom) instead of its Starting Room Node, and
/// the player is moved to the room's spawn point.
///
/// When the main scene is already loaded (normal play), this does nothing.
/// </summary>
public static class RoomStandalonePlay
{
    /// <summary>The scene with the player, camera, HUD, fog and RoomStreamManager. Must be in Build Settings.</summary>
    public const string MainSceneName = "Test main";

    /// <summary>
    /// The room being played on its own, or null in normal play. RoomStreamManager starts from it, and treats it as
    /// already loaded so it isn't loaded a second time.
    /// </summary>
    public static RoomNode StartRoom { get; private set; }

    static RoomSceneRoot playedRoot;

    // AfterSceneLoad runs once when play starts, after the active scene has loaded and run Awake.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void OnGameStarted()
    {
        // Statics survive between play sessions when domain reload is off, so clear them first.
        StartRoom = null;
        playedRoot = null;
        SceneManager.sceneLoaded -= OnMainSceneLoaded;

        // The main scene is open too, so loading it here would make a second copy. Checked by name because it may still be
        // loading: with several scenes open, only the active one is sure to be ready at this point.
        if (SceneManager.GetSceneByName(MainSceneName).IsValid()) return;

        // Some other scene with its own stream manager is already here: normal play.
        if (Object.FindAnyObjectByType<RoomStreamManager>(FindObjectsInactive.Include) != null) return;

        Scene played = SceneManager.GetActiveScene();
        RoomSceneRoot root = FindInScene<RoomSceneRoot>(played);
        if (root == null || root.roomData == null) return; // Not a room scene: leave it alone.

        if (!Application.CanStreamedLevelBeLoaded(MainSceneName))
        {
            Debug.LogWarning($"[Fog World] Can't play {played.name} on its own: '{MainSceneName}' isn't in Build Settings.");
            return;
        }

        StartRoom = root.roomData;
        playedRoot = root;
        SceneManager.sceneLoaded += OnMainSceneLoaded;
        SceneManager.LoadScene(MainSceneName, LoadSceneMode.Additive);
    }

    // Runs after the main scene's Awake/OnEnable and before its Start, so the camera and stream manager start
    // from the player's new position.
    static void OnMainSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != MainSceneName) return;
        SceneManager.sceneLoaded -= OnMainSceneLoaded;

        // Make the main scene active, as in normal play: new objects (bullets, effects) are created in the active
        // scene, and the played room can be streamed out later like any other.
        SceneManager.SetActiveScene(scene);

        var player = FindInScene<PlayerController>(scene);
        if (player == null || playedRoot == null) return;

        Room room = FindInScene<Room>(playedRoot.gameObject.scene);
        Vector2 spawn = room != null && room.spawnPoint != null
            ? (Vector2)room.spawnPoint.position
            : (Vector2)playedRoot.transform.position;
        player.TeleportTo(spawn);
    }

    static T FindInScene<T>(Scene scene) where T : Component
    {
        if (!scene.IsValid() || !scene.isLoaded) return null;
        foreach (var rootObject in scene.GetRootGameObjects())
        {
            var found = rootObject.GetComponentInChildren<T>(true);
            if (found != null) return found;
        }
        return null;
    }
}

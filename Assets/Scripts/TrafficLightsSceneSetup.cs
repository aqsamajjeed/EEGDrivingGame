#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Editor helper: creates Assets/Scenes/TrafficLights.unity (with the level builder on it) if it does not
// exist yet, and adds it to the build list so the level buttons in the menus can load it.
[InitializeOnLoad]
public static class TrafficLightsSceneSetup
{
    const string ScenePath = "Assets/Scenes/TrafficLights.unity";

    static TrafficLightsSceneSetup()
    {
        EditorApplication.delayCall += EnsureSceneRegistered;
    }

    static void EnsureSceneRegistered()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying) return;

        string fullPath = Path.Combine(Application.dataPath, "Scenes/TrafficLights.unity");
        if (!File.Exists(fullPath))
        {
            // do not throw away unsaved work in the scene that is open right now
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var go = new GameObject("TrafficLightsLevelBuilder");
            go.AddComponent<TrafficLightsLevelBuilder>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[TrafficLights] Created " + ScenePath);
        }

        var scenes = EditorBuildSettings.scenes;
        foreach (var s in scenes)
            if (s.path == ScenePath) return;

        var list = new EditorBuildSettingsScene[scenes.Length + 1];
        scenes.CopyTo(list, 0);
        list[list.Length - 1] = new EditorBuildSettingsScene(ScenePath, true);
        EditorBuildSettings.scenes = list;
        Debug.Log("[TrafficLights] Added " + ScenePath + " to the build list at index " + (list.Length - 1));
    }
}
#endif

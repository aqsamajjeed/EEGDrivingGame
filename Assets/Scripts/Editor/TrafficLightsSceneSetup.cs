#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using System.IO;
using UnityEngine;

[InitializeOnLoad]
public static class TrafficLightsSceneSetup
{
    static TrafficLightsSceneSetup()
    {
        EditorApplication.delayCall += EnsureSceneRegistered;
    }

    static void EnsureSceneRegistered()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying)
            return;

        string scenePath = "Assets/Scenes/TrafficLights.unity";
        string fullPath = Path.Combine(Application.dataPath, "Scenes/TrafficLights.unity");

        if (!File.Exists(fullPath))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            
            var go = new GameObject("TrafficLightsLevelBuilder");
            go.AddComponent<TrafficLightsLevelBuilder>();
            
            EditorSceneManager.SaveScene(scene, scenePath);
            Debug.Log("[TrafficLights] Automatically created TrafficLights.unity scene.");
        }

        var originalScenes = EditorBuildSettings.scenes;
        bool found = false;
        foreach (var s in originalScenes)
        {
            if (s.path == scenePath) { found = true; break; }
        }

        if (!found)
        {
            var newScenes = new EditorBuildSettingsScene[originalScenes.Length + 1];
            originalScenes.CopyTo(newScenes, 0);
            newScenes[newScenes.Length - 1] = new EditorBuildSettingsScene(scenePath, true);
            EditorBuildSettings.scenes = newScenes;
            Debug.Log("[TrafficLights] Automatically added TrafficLights.unity to Build Settings at index 2.");
        }
    }
}
#endif

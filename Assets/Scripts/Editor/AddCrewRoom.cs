using System.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Puts the crew room (the screen with four slots before a job) in the ShowHome scene.
// Safe to run again: it keeps the one that's there.
public static class AddCrewRoom
{
    const string HouseScene = "Assets/Scenes/ShowHome.unity";

    [MenuItem("Tools/Zombie Game/Add Crew Room")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("Stop Play mode first, then run this again.");
            return;
        }
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(HouseScene) == null)
        {
            Debug.LogWarning("Run Build Classic House first.");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Scene scene = EditorSceneManager.OpenScene(HouseScene);
        CrewRoom room = Object.FindAnyObjectByType<CrewRoom>();
        GameObject holder = room != null ? room.gameObject : new GameObject("CrewRoom");
        if (holder.GetComponent<NetworkObject>() == null) holder.AddComponent<NetworkObject>();
        if (room == null) holder.AddComponent<CrewRoom>();
        if (holder.GetComponent<LobbyStage>() == null) holder.AddComponent<LobbyStage>();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        // Reopening lets Netcode give it a permanent network ID.
        scene = EditorSceneManager.OpenScene(HouseScene);
        NetworkObject[] networked = Object.FindObjectsByType<NetworkObject>();
        foreach (NetworkObject item in networked) EditorUtility.SetDirty(item);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        long[] ids = networked.Select(item => new SerializedObject(item).FindProperty("GlobalObjectIdHash").longValue).ToArray();
        if (ids.Contains(0) || ids.Distinct().Count() != ids.Length)
            Debug.LogError("Something is missing its network ID. Tell Claude before you press Play.");
        else
            Debug.Log("CREW ROOM READY. Press Play and host a game.");
    }
}

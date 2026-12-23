using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Builds the milestone 1 test scene: a floor, a player prefab and a box to carry.
public static class SoloTestSetup
{
    const string PrefabFolder = "Assets/Prefabs";
    const string PrefabPath = PrefabFolder + "/Player.prefab";
    const string ScenePath = "Assets/Scenes/SoloTest.unity";

    [MenuItem("Tools/Zombie Game/Build Solo Test Scene")]
    public static void Build()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
        {
            Debug.LogWarning(ScenePath + " already exists. Delete it first to rebuild it.");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        Camera.main.transform.SetPositionAndRotation(new Vector3(0f, 6f, -10f), Quaternion.Euler(25f, 0f, 0f));

        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor";
        floor.transform.localScale = new Vector3(4f, 1f, 4f);

        GameObject playerPrefab = BuildPlayerPrefab();
        BuildBox();
        BuildNetworkManager(playerPrefab);
        new GameObject("JoinMenu").AddComponent<JoinMenu>();

        EditorSceneManager.SaveScene(scene, ScenePath);

        // Reopening lets Netcode give the box its permanent network ID.
        scene = EditorSceneManager.OpenScene(ScenePath);
        EditorUtility.SetDirty(Object.FindAnyObjectByType<CarryBox>().GetComponent<NetworkObject>());
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }
            .Concat(EditorBuildSettings.scenes.Where(s => s.path != ScenePath)).ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("SOLO TEST SCENE READY: press Play, then Host.");
    }

    static GameObject BuildPlayerPrefab()
    {
        if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder("Assets", "Prefabs");

        GameObject player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        player.name = "Player";
        Object.DestroyImmediate(player.GetComponent<CapsuleCollider>());
        player.AddComponent<CharacterController>();
        player.AddComponent<NetworkObject>();
        player.AddComponent<NetworkTransform>().AuthorityMode = NetworkTransform.AuthorityModes.Owner;

        var cameraObject = new GameObject("PlayerCamera");
        cameraObject.transform.SetParent(player.transform, false);
        cameraObject.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.nearClipPlane = 0.05f;
        camera.depth = 1f;
        camera.enabled = false;

        var move = new SerializedObject(player.AddComponent<PlayerMove>());
        move.FindProperty("playerCamera").objectReferenceValue = camera;
        move.ApplyModifiedPropertiesWithoutUndo();

        PrefabUtility.SaveAsPrefabAsset(player, PrefabPath);
        Object.DestroyImmediate(player);

        // Saving again after import stores the prefab's permanent network ID.
        AssetDatabase.ImportAsset(PrefabPath, ImportAssetOptions.ForceUpdate);
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        EditorUtility.SetDirty(prefab.GetComponent<NetworkObject>());
        return PrefabUtility.SavePrefabAsset(prefab);
    }

    static void BuildBox()
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = "CarryBox";
        box.transform.position = new Vector3(0f, 1f, 4f);
        box.AddComponent<Rigidbody>();
        box.AddComponent<NetworkObject>();
        box.AddComponent<NetworkTransform>();
        box.AddComponent<NetworkRigidbody>();
        box.AddComponent<CarryBox>();
    }

    static void BuildNetworkManager(GameObject playerPrefab)
    {
        var holder = new GameObject("NetworkManager");
        var transport = holder.AddComponent<UnityTransport>();
        var manager = holder.AddComponent<NetworkManager>();
        manager.NetworkConfig ??= new NetworkConfig();
        manager.NetworkConfig.NetworkTransport = transport;
        manager.NetworkConfig.PlayerPrefab = playerPrefab;
        EditorUtility.SetDirty(manager);
    }
}

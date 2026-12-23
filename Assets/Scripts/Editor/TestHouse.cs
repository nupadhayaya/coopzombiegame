using Unity.AI.Navigation;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Puts a room with three doorways around the start of the SoloTest scene, and
// gives the player planks to board them up with.
public static class TestHouse
{
    const string ScenePath = "Assets/Scenes/SoloTest.unity";
    const string PlayerPath = "Assets/Prefabs/Player.prefab";
    const string HouseName = "TestHouse";

    const float WallHeight = 2.6f;
    const float DoorHeight = 2.2f;
    const float DoorWidth = 2f;
    const float Thickness = 0.3f;

    [MenuItem("Tools/Zombie Game/Add Test House")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("Stop Play mode first, then run this again.");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Scene scene = EditorSceneManager.OpenScene(ScenePath);
        if (GameObject.Find(HouseName) != null)
        {
            Debug.LogWarning("The test house is already here. Delete it first to rebuild it.");
            return;
        }

        AddPlankBag();

        Material wall = FindMaterial("Wall");
        Material plank = PlankMaterial(wall);
        Transform house = new GameObject(HouseName).transform;

        // The room runs from x -5.5 to 5.5 and z -4 to 5.5.
        SolidWall(house, wall, new Vector3(0f, 0f, -4f), 0f, 11f + Thickness);
        WallWithDoor(house, wall, plank, "NorthDoor", new Vector3(0f, 0f, 5.5f), 0f, 5.5f, 5.5f);
        WallWithDoor(house, wall, plank, "EastDoor", new Vector3(5.5f, 0f, -1.5f), 90f, 7f, 2.5f);
        WallWithDoor(house, wall, plank, "WestDoor", new Vector3(-5.5f, 0f, -1.5f), 90f, 7f, 2.5f);

        BakeNavMesh();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        // Reopening lets Netcode give each doorway its permanent network ID.
        scene = EditorSceneManager.OpenScene(ScenePath);
        foreach (Barricade barricade in Object.FindObjectsByType<Barricade>())
            EditorUtility.SetDirty(barricade.GetComponent<NetworkObject>());
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        bool ready = HasNetworkId(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath).GetComponent<NetworkObject>());
        foreach (Barricade barricade in Object.FindObjectsByType<Barricade>())
            ready &= HasNetworkId(barricade.GetComponent<NetworkObject>());

        if (ready) Debug.Log("TEST HOUSE READY: press Play, Host, then hold F at a doorway.");
        else Debug.LogError("Something is missing its network ID. Tell Claude before you press Play.");
    }

    static void AddPlankBag()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath).GetComponent<PlankBag>() != null) return;

        GameObject player = PrefabUtility.LoadPrefabContents(PlayerPath);
        player.AddComponent<PlankBag>();
        PrefabUtility.SaveAsPrefabAsset(player, PlayerPath);
        PrefabUtility.UnloadPrefabContents(player);

        // Saving again after import stores the prefab's permanent network ID.
        AssetDatabase.ImportAsset(PlayerPath, ImportAssetOptions.ForceUpdate);
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
        EditorUtility.SetDirty(prefab.GetComponent<NetworkObject>());
        PrefabUtility.SavePrefabAsset(prefab);
    }

    // "left" and "right" are how far the wall runs from the middle of the door.
    // Turned 90 degrees, left points along +z and right along -z.
    static void WallWithDoor(Transform house, Material wall, Material plank, string name, Vector3 door, float turn, float left, float right)
    {
        Quaternion rotation = Quaternion.Euler(0f, turn, 0f);
        float half = DoorWidth * 0.5f;

        Piece(house, wall, door, rotation, -(half + left) * 0.5f, left - half, 0f, WallHeight);
        Piece(house, wall, door, rotation, (half + right) * 0.5f, right - half, 0f, WallHeight);
        Piece(house, wall, door, rotation, 0f, DoorWidth, DoorHeight, WallHeight);

        var opening = new GameObject(name);
        opening.transform.SetParent(house, false);
        opening.transform.SetPositionAndRotation(door, rotation);
        opening.AddComponent<NetworkObject>();
        var barricade = new SerializedObject(opening.AddComponent<Barricade>());
        barricade.FindProperty("width").floatValue = DoorWidth;
        barricade.FindProperty("plankMaterial").objectReferenceValue = plank;
        barricade.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SolidWall(Transform house, Material material, Vector3 middle, float turn, float length)
    {
        Piece(house, material, middle, Quaternion.Euler(0f, turn, 0f), 0f, length, 0f, WallHeight);
    }

    static void Piece(Transform house, Material material, Vector3 origin, Quaternion rotation,
        float along, float length, float bottom, float top)
    {
        GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
        piece.name = "HouseWall";
        piece.transform.SetParent(house, false);
        piece.transform.SetPositionAndRotation(
            origin + rotation * new Vector3(along, (bottom + top) * 0.5f, 0f), rotation);
        piece.transform.localScale = new Vector3(length, top - bottom, Thickness);
        if (material != null) piece.GetComponent<Renderer>().sharedMaterial = material;
    }

    static void BakeNavMesh()
    {
        NavMeshSurface surface = Object.FindAnyObjectByType<NavMeshSurface>();
        string path = AssetDatabase.GetAssetPath(surface.navMeshData);
        if (string.IsNullOrEmpty(path)) path = "Assets/Scenes/SoloTestNavMesh.asset";
        surface.BuildNavMesh();
        AssetDatabase.CreateAsset(surface.navMeshData, path);
        EditorUtility.SetDirty(surface);
    }

    static Material FindMaterial(string name)
    {
        foreach (string id in AssetDatabase.FindAssets(name + " t:Material", new[] { "Assets" }))
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(id));
            if (material != null && material.name == name) return material;
        }
        return null;
    }

    static Material PlankMaterial(Material wall)
    {
        Material plank = FindMaterial("Plank");
        if (plank != null) return plank;

        plank = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        plank.SetColor("_BaseColor", new Color(0.62f, 0.42f, 0.22f));
        string wallPath = AssetDatabase.GetAssetPath(wall);
        string folder = string.IsNullOrEmpty(wallPath) ? "Assets/Prefabs" : System.IO.Path.GetDirectoryName(wallPath);
        AssetDatabase.CreateAsset(plank, folder + "/Plank.mat");
        return plank;
    }

    static bool HasNetworkId(NetworkObject target)
    {
        return new SerializedObject(target).FindProperty("GlobalObjectIdHash").longValue != 0;
    }
}

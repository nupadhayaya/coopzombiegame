using Unity.AI.Navigation;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

// Adds the gun, zombies, bodies and stress test to the SoloTest scene.
public static class Milestone2Setup
{
    const string ScenePath = "Assets/Scenes/SoloTest.unity";
    const string NavMeshPath = "Assets/Scenes/SoloTestNavMesh.asset";
    const string PlayerPath = "Assets/Prefabs/Player.prefab";
    const string ZombiePath = "Assets/Prefabs/Zombie.prefab";
    const string BodyPath = "Assets/Prefabs/ZombieBody.prefab";
    const string MaterialFolder = "Assets/Materials";

    [MenuItem("Tools/Zombie Game/Add Gun and Zombies")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Scene scene = EditorSceneManager.OpenScene(ScenePath);

        if (Object.FindAnyObjectByType<ZombieSpawner>() != null)
        {
            Debug.LogWarning("The gun and zombies are already set up in this scene.");
            return;
        }

        NameLayer(GameLayers.Player, "Player");
        NameLayer(GameLayers.Zombie, "Zombie");
        NameLayer(GameLayers.Body, "Body");
        if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder("Assets", "Materials");

        UpgradePlayer();
        NetworkObject body = BuildBody();
        NetworkObject zombie = BuildZombie(body);
        BuildWalls();
        BakeNavMesh();

        var spawner = new SerializedObject(new GameObject("ZombieSpawner").AddComponent<ZombieSpawner>());
        spawner.FindProperty("zombiePrefab").objectReferenceValue = zombie;
        spawner.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("MILESTONE 2 READY: press Play, Host, then Z for a zombie.");
    }

    static void UpgradePlayer()
    {
        GameObject player = PrefabUtility.LoadPrefabContents(PlayerPath);
        SetLayer(player, GameLayers.Player);
        Camera camera = player.GetComponentInChildren<Camera>(true);

        GameObject pistol = Part(PrimitiveType.Cube, "Pistol", camera.transform,
            new Vector3(0.25f, -0.22f, 0.5f), new Vector3(0.06f, 0.1f, 0.3f), Paint("Gun", new Color(0.12f, 0.12f, 0.14f)));
        pistol.layer = GameLayers.Player;

        var muzzle = new GameObject("Muzzle").transform;
        muzzle.SetParent(camera.transform, false);
        muzzle.localPosition = new Vector3(0.25f, -0.19f, 0.68f);

        LineRenderer tracer = muzzle.gameObject.AddComponent<LineRenderer>();
        tracer.useWorldSpace = true;
        tracer.positionCount = 2;
        tracer.startWidth = 0.02f;
        tracer.endWidth = 0.01f;
        tracer.sharedMaterial = Paint("Tracer", new Color(1f, 0.85f, 0.3f), "Universal Render Pipeline/Unlit");
        tracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        tracer.enabled = false;

        player.AddComponent<PlayerHealth>();
        var gun = new SerializedObject(player.AddComponent<Gun>());
        gun.FindProperty("aimCamera").objectReferenceValue = camera;
        gun.FindProperty("muzzle").objectReferenceValue = muzzle;
        gun.FindProperty("tracer").objectReferenceValue = tracer;
        gun.ApplyModifiedPropertiesWithoutUndo();

        PrefabUtility.SaveAsPrefabAsset(player, PlayerPath);
        PrefabUtility.UnloadPrefabContents(player);
    }

    static NetworkObject BuildZombie(NetworkObject bodyPrefab)
    {
        Material skin = Paint("ZombieSkin", new Color(0.45f, 0.6f, 0.35f));
        Material clothes = Paint("ZombieClothes", new Color(0.3f, 0.28f, 0.35f));

        var zombie = new GameObject("Zombie");
        var torso = zombie.AddComponent<CapsuleCollider>();
        torso.height = 1.5f;
        torso.radius = 0.32f;
        torso.center = new Vector3(0f, 0.75f, 0f);

        Part(PrimitiveType.Capsule, "Torso", zombie.transform, new Vector3(0f, 0.75f, 0f), new Vector3(0.6f, 0.75f, 0.45f), clothes);
        Part(PrimitiveType.Cube, "LeftArm", zombie.transform, new Vector3(-0.3f, 1.15f, 0.35f), new Vector3(0.12f, 0.12f, 0.7f), skin);
        Part(PrimitiveType.Cube, "RightArm", zombie.transform, new Vector3(0.3f, 1.1f, 0.35f), new Vector3(0.12f, 0.12f, 0.7f), skin);
        GameObject head = Part(PrimitiveType.Sphere, "Head", zombie.transform, new Vector3(0f, 1.65f, 0f), Vector3.one * 0.42f, skin);
        SphereCollider headCollider = head.AddComponent<SphereCollider>();
        SetLayer(zombie, GameLayers.Zombie);

        NavMeshAgent agent = zombie.AddComponent<NavMeshAgent>();
        agent.radius = 0.35f;
        agent.height = 1.8f;
        agent.acceleration = 12f;
        agent.angularSpeed = 240f;
        agent.enabled = false; // the host turns it on

        zombie.AddComponent<NetworkObject>();
        SlimTransform(zombie.AddComponent<NetworkTransform>());
        var brain = new SerializedObject(zombie.AddComponent<Zombie>());
        brain.FindProperty("head").objectReferenceValue = headCollider;
        brain.FindProperty("bodyPrefab").objectReferenceValue = bodyPrefab;
        brain.ApplyModifiedPropertiesWithoutUndo();

        return SaveNetworkPrefab(zombie, ZombiePath);
    }

    static NetworkObject BuildBody()
    {
        Material skin = Paint("ZombieSkin", new Color(0.45f, 0.6f, 0.35f));
        Material clothes = Paint("ZombieClothes", new Color(0.3f, 0.28f, 0.35f));

        var body = new GameObject("ZombieBody");
        var shape = body.AddComponent<CapsuleCollider>();
        shape.height = 1.8f;
        shape.radius = 0.28f;

        Part(PrimitiveType.Capsule, "Torso", body.transform, new Vector3(0f, -0.15f, 0f), new Vector3(0.55f, 0.75f, 0.42f), clothes);
        Part(PrimitiveType.Sphere, "Head", body.transform, new Vector3(0f, 0.72f, 0f), Vector3.one * 0.4f, skin);
        SetLayer(body, GameLayers.Body);

        Rigidbody rigidbody = body.AddComponent<Rigidbody>();
        rigidbody.mass = 60f;
        rigidbody.angularDamping = 1f;
        body.AddComponent<NetworkObject>();
        body.AddComponent<NetworkTransform>();
        body.AddComponent<NetworkRigidbody>();
        body.AddComponent<CarryBox>();
        body.AddComponent<ZombieBody>();
        return SaveNetworkPrefab(body, BodyPath);
    }

    // Zombies only move on the ground and turn, so don't send the rest.
    static void SlimTransform(NetworkTransform sync)
    {
        sync.SyncRotAngleX = false;
        sync.SyncRotAngleZ = false;
        sync.SyncScaleX = false;
        sync.SyncScaleY = false;
        sync.SyncScaleZ = false;
    }

    static void BuildWalls()
    {
        Material wall = Paint("Wall", new Color(0.55f, 0.5f, 0.45f));
        var walls = new GameObject("Walls").transform;
        Wall(walls, wall, new Vector3(-6f, 1f, 7f), new Vector3(7f, 2f, 0.4f));
        Wall(walls, wall, new Vector3(7f, 1f, 5f), new Vector3(0.4f, 2f, 7f));
        Wall(walls, wall, new Vector3(-7f, 1f, -6f), new Vector3(0.4f, 2f, 6f));
        Wall(walls, wall, new Vector3(5f, 0.5f, -7f), new Vector3(6f, 1f, 0.4f));
    }

    static void Wall(Transform parent, Material material, Vector3 position, Vector3 size)
    {
        GameObject wall = Part(PrimitiveType.Cube, "Wall", parent, position, size, material);
        wall.AddComponent<BoxCollider>();
    }

    static void BakeNavMesh()
    {
        // Things that move must not leave a permanent hole in the walkable area.
        foreach (CarryBox box in Object.FindObjectsByType<CarryBox>())
            box.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;

        NavMeshSurface surface = new GameObject("NavMesh").AddComponent<NavMeshSurface>();
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.BuildNavMesh();
        AssetDatabase.CreateAsset(surface.navMeshData, NavMeshPath);
        EditorUtility.SetDirty(surface);
    }

    static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 size, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = name;
        Object.DestroyImmediate(part.GetComponent<Collider>());
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = size;
        part.GetComponent<Renderer>().sharedMaterial = material;
        return part;
    }

    static Material Paint(string name, Color color, string shader = "Universal Render Pipeline/Lit")
    {
        string path = MaterialFolder + "/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;

        material = new Material(Shader.Find(shader));
        material.SetColor("_BaseColor", color);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static NetworkObject SaveNetworkPrefab(GameObject source, string path)
    {
        PrefabUtility.SaveAsPrefabAsset(source, path);
        Object.DestroyImmediate(source);

        // Saving again after import stores the prefab's permanent network ID.
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        EditorUtility.SetDirty(prefab.GetComponent<NetworkObject>());
        return PrefabUtility.SavePrefabAsset(prefab).GetComponent<NetworkObject>();
    }

    static void SetLayer(GameObject root, int layer)
    {
        foreach (Transform part in root.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = layer;
    }

    static void NameLayer(int index, string name)
    {
        var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty slot = tags.FindProperty("layers").GetArrayElementAtIndex(index);
        if (slot.stringValue == name) return;
        if (!string.IsNullOrEmpty(slot.stringValue)) Debug.LogWarning("Layer " + index + " was called " + slot.stringValue);
        slot.stringValue = name;
        tags.ApplyModifiedPropertiesWithoutUndo();
    }
}

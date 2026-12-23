using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Unity.AI.Navigation;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Builds the classic house in its own scene, from the list of boxes in
// ClassicHouse.txt. Run it again to rebuild. Anything you changed by hand inside
// the ClassicHouse object is replaced.
public static class ClassicHouse
{
    const string TestScene = "Assets/Scenes/SoloTest.unity";
    const string HouseScene = "Assets/Scenes/ShowHome.unity";
    const string NavMeshFolder = "Assets/Scenes/ShowHome";
    const string PlanPath = "Assets/Scripts/Editor/ClassicHouse.txt";
    const string ArtFolder = "Assets/Art/ShowHome";
    const string HouseName = "ClassicHouse";
    const float SidingSize = 2.6f;      // meters covered by one copy of the siding

    static readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>
    {
        { "Plaster", new Color(0.70f, 0.63f, 0.53f) }, { "Boards", new Color(0.42f, 0.28f, 0.17f) },
        { "Concrete", new Color(0.48f, 0.47f, 0.45f) }, { "Roof", new Color(0.24f, 0.20f, 0.20f) },
        { "Trim", new Color(0.80f, 0.77f, 0.70f) }, { "Rail", new Color(0.78f, 0.74f, 0.66f) },
        { "Picket", new Color(0.74f, 0.71f, 0.64f) }, { "Lumber", new Color(0.72f, 0.54f, 0.32f) },
        { "Leaves", new Color(0.22f, 0.30f, 0.14f) }, { "Bark", new Color(0.26f, 0.18f, 0.12f) },
        { "CarPaint", new Color(0.55f, 0.36f, 0.12f) }, { "Van", new Color(0.80f, 0.78f, 0.72f) },
        { "Pool", new Color(0.20f, 0.42f, 0.55f) }, { "Road", new Color(0.17f, 0.17f, 0.18f) },
    };

    static readonly Dictionary<string, Material> painted = new Dictionary<string, Material>();

    [MenuItem("Tools/Zombie Game/Build Classic House")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("Stop Play mode first, then run this again.");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(HouseScene) == null
            && !AssetDatabase.CopyAsset(TestScene, HouseScene))
        {
            Debug.LogError("Couldn't copy the SoloTest scene.");
            return;
        }

        Scene scene = EditorSceneManager.OpenScene(HouseScene);
        foreach (string old in new[] { "TestHouse", "Walls", "ParkourCourse", "CarryBox", HouseName })
        {
            GameObject found = GameObject.Find(old);
            if (found != null) Object.DestroyImmediate(found);
        }

        painted.Clear();
        Transform house = new GameObject(HouseName).transform;
        ReadPlan(house);
        LayGround();
        AddLamps(house);
        BakeNavMesh();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        // Reopening lets Netcode give everything its permanent network ID.
        scene = EditorSceneManager.OpenScene(HouseScene);
        NetworkObject[] networked = Object.FindObjectsByType<NetworkObject>();
        foreach (NetworkObject item in networked) EditorUtility.SetDirty(item);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        // The first scene in the list is the one a built game opens.
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(HouseScene, true) }
            .Concat(EditorBuildSettings.scenes.Where(s => s.path != HouseScene)).ToArray();
        AssetDatabase.SaveAssets();

        long[] ids = networked.Select(n => new SerializedObject(n).FindProperty("GlobalObjectIdHash").longValue).ToArray();
        if (ids.Contains(0) || ids.Distinct().Count() != ids.Length)
            Debug.LogError("Some objects are missing their network ID. Tell Claude before you press Play.");
        else
            Debug.Log("CLASSIC HOUSE READY: press Play, Host, then X for waves.");
    }

    static void ReadPlan(Transform house)
    {
        var groups = new Dictionary<string, Transform>();
        var spawns = new List<Transform>();
        var rooms = new List<RoomNames.Room>();

        foreach (string line in File.ReadAllLines(PlanPath))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            string[] part = line.Split('|');
            switch (part[0])
            {
                case "box":
                    AddBox(Group(groups, house, part[1]), part);
                    break;
                case "door":
                    AddOpening(Group(groups, house, "Openings"), part);
                    break;
                case "spawn":
                    Transform spawn = new GameObject(part[1]).transform;
                    spawn.SetParent(Group(groups, house, "ZombieSpawns"), false);
                    spawn.position = new Vector3(Number(part[2]), 0f, Number(part[3]));
                    spawns.Add(spawn);
                    break;
                case "place":
                    GameObject thing = GameObject.Find(part[1]);
                    if (thing == null) break;
                    thing.transform.position = new Vector3(Number(part[2]), Number(part[3]), Number(part[4]));
                    if (part[1] == "Shop") thing.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                    break;
                case "room":
                    rooms.Add(new RoomNames.Room
                    {
                        name = part[1],
                        min = new Vector3(Number(part[2]), Number(part[6]), Number(part[4])),
                        max = new Vector3(Number(part[3]), Number(part[6]), Number(part[5])),
                    });
                    break;
            }
        }

        house.gameObject.AddComponent<RoomNames>().rooms = rooms.ToArray();

        var spawner = new SerializedObject(Object.FindAnyObjectByType<ZombieSpawner>());
        SerializedProperty list = spawner.FindProperty("spawnPoints");
        list.arraySize = spawns.Count;
        for (int i = 0; i < spawns.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = spawns[i];
        spawner.ApplyModifiedPropertiesWithoutUndo();
    }

    static void AddBox(Transform parent, string[] part)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = part[1];
        box.transform.SetParent(parent, false);
        box.transform.position = new Vector3(Number(part[3]), Number(part[4]), Number(part[5]));
        box.transform.localScale = new Vector3(Number(part[6]), Number(part[7]), Number(part[8]));
        box.transform.rotation = Quaternion.Euler(Number(part[9]), 0f, 0f);

        bool solid = part[10].Contains("c");
        if (!solid) Object.DestroyImmediate(box.GetComponent<Collider>());
        else if (!part[10].Contains("n")) box.AddComponent<NavMeshModifier>().ignoreFromBuild = true;

        if (part[10].Contains("i"))
        {
            // An invisible wall that stops players. Zombies and bullets go through.
            Object.DestroyImmediate(box.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(box.GetComponent<MeshFilter>());
            box.layer = 2;
            return;
        }

        box.GetComponent<Renderer>().sharedMaterial = MaterialFor(part[2], box.transform.localScale);
        GameObjectUtility.SetStaticEditorFlags(box, StaticEditorFlags.BatchingStatic);
    }

    static void AddOpening(Transform parent, string[] part)
    {
        float width = Number(part[6]);
        bool window = part[7] == "window";

        var opening = new GameObject(part[1]);
        opening.transform.SetParent(parent, false);
        opening.transform.SetPositionAndRotation(
            new Vector3(Number(part[2]), Number(part[3]), Number(part[4])), Quaternion.Euler(0f, Number(part[5]), 0f));
        opening.AddComponent<NetworkObject>();

        var barricade = new SerializedObject(opening.AddComponent<Barricade>());
        barricade.FindProperty("width").floatValue = width;
        barricade.FindProperty("window").boolValue = window;
        barricade.FindProperty("plankMaterial").objectReferenceValue = FindMaterial("Plank");
        barricade.ApplyModifiedPropertiesWithoutUndo();

        if (!window) return;

        // Lets zombies plan a route through the window. They climb it slowly, so
        // an open door is usually quicker.
        NavMeshLink link = opening.AddComponent<NavMeshLink>();
        link.startPoint = new Vector3(0f, 0f, -0.8f);
        link.endPoint = new Vector3(0f, 0f, 0.8f);
        link.width = width - 0.8f;
        link.bidirectional = true;
        link.costModifier = 3f;
    }

    static void LayGround()
    {
        GameObject floor = GameObject.Find("Floor");
        floor.transform.position = new Vector3(2f, 0f, 9f);
        floor.transform.localScale = new Vector3(10f, 1f, 10f);

        Texture2D lot = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtFolder + "/Lot.png");
        floor.GetComponent<Renderer>().sharedMaterial = Paint("Lot wide", Color.white, lot, Vector2.one * 25f);
    }

    static void AddLamps(Transform house)
    {
        RetroLook look = Object.FindAnyObjectByType<RetroLook>();
        if (look == null)
        {
            Debug.LogWarning("There's no ShowHomeLook in this scene, so the house has no lamps.");
            return;
        }

        Transform lamps = look.transform.Find("Lamps");
        while (lamps.childCount > 0) Object.DestroyImmediate(lamps.GetChild(0).gameObject);

        foreach (RoomNames.Room room in house.GetComponent<RoomNames>().rooms)
        {
            if (room.name == "Stairs") continue;
            Vector3 middle = (room.min + room.max) * 0.5f;
            float size = Mathf.Max(room.max.x - room.min.x, room.max.z - room.min.z);
            Lamp(lamps, room.name + " bulb", middle + Vector3.up * 2.1f, new Color(1f, 0.80f, 0.52f), 2.2f, size * 0.6f + 2.5f);
        }

        // A porch lamp over every outside door.
        Vector3 center = new Vector3(2f, 0f, 11f);
        foreach (Barricade door in Object.FindObjectsByType<Barricade>())
        {
            if (door.GetComponent<NavMeshLink>() != null) continue;
            Vector3 position = door.transform.position;
            Vector3 outward = Vector3.Dot(position - center, door.transform.forward) > 0f
                ? door.transform.forward : -door.transform.forward;

            Light porch = Lamp(lamps, "PorchLamp", position + Vector3.up * 2.6f + outward * 0.35f,
                new Color(1f, 0.55f, 0.18f), 18f, 14f);
            porch.type = LightType.Spot;
            porch.spotAngle = 125f;
            porch.innerSpotAngle = 50f;
            porch.shadows = LightShadows.Hard;
            porch.transform.rotation = Quaternion.LookRotation(outward + Vector3.down * 0.75f);
            Lamp(lamps, "PorchGlow", position + Vector3.up * 2.4f + outward * 1.1f, new Color(1f, 0.55f, 0.18f), 4f, 8f);
        }
    }

    static Light Lamp(Transform parent, string name, Vector3 position, Color color, float strength, float range)
    {
        Light lamp = new GameObject(name).AddComponent<Light>();
        lamp.transform.SetParent(parent, false);
        lamp.transform.position = position;
        lamp.type = LightType.Point;
        lamp.color = color;
        lamp.intensity = strength;
        lamp.range = range;
        return lamp;
    }

    public static void BakeNavMesh()
    {
        if (!AssetDatabase.IsValidFolder(NavMeshFolder)) AssetDatabase.CreateFolder("Assets/Scenes", "ShowHome");
        NavMeshSurface surface = Object.FindAnyObjectByType<NavMeshSurface>();
        surface.BuildNavMesh();
        AssetDatabase.CreateAsset(surface.navMeshData, NavMeshFolder + "/NavMesh.asset");
        EditorUtility.SetDirty(surface);
    }

    static Material MaterialFor(string name, Vector3 size)
    {
        if (name != "Siding") return Paint("House " + name, Colors[name], null, Vector2.one);

        // Each size of wall needs its own material, so the siding isn't stretched.
        float length = Mathf.Max(size.x, size.z);
        Texture2D siding = AssetDatabase.LoadAssetAtPath<Texture2D>(ArtFolder + "/Siding.png");
        return Paint("Siding " + Mathf.RoundToInt(length * 10f) + "x" + Mathf.RoundToInt(size.y * 10f),
            Color.white, siding, new Vector2(length, size.y) / SidingSize);
    }

    static Material Paint(string name, Color color, Texture2D texture, Vector2 repeat)
    {
        if (painted.TryGetValue(name, out Material material)) return material;

        string path = ArtFolder + "/" + name + ".mat";
        material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", color);
            if (texture != null) material.SetTexture("_BaseMap", texture);
            material.SetTextureScale("_BaseMap", repeat);
            material.SetFloat("_Smoothness", 0f);
            AssetDatabase.CreateAsset(material, path);
        }
        painted[name] = material;
        return material;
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

    static Transform Group(Dictionary<string, Transform> groups, Transform house, string name)
    {
        if (groups.TryGetValue(name, out Transform group)) return group;
        group = new GameObject(name).transform;
        group.SetParent(house, false);
        groups[name] = group;
        return group;
    }

    static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
}

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Unity.AI.Navigation;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Dresses the gray house: walls, roof, trim, furniture, and the mess people left when
// they ran. Prefabs and materials that already exist are left alone, so your own
// changes to them are safe. Everything it places goes in Furniture > Living room and
// Furniture > House, which it clears and refills each time.
public static class DressHouse
{
    const string HouseScene = "Assets/Scenes/ShowHome.unity";
    const string HousePlanPath = "Assets/Scripts/Editor/ClassicHouse.txt";
    const string PrefabFolder = "Assets/Prefabs/";
    const string PilePath = "Assets/Prefabs/PlankPile.prefab";
    const string PlayerPath = "Assets/Prefabs/Player.prefab";
    const string CanPath = "Assets/Prefabs/GasCan.prefab";
    const string HouseName = "ClassicHouse";
    const float FloorHeight = 0.046f;
    const float UpstairsHeight = 2.958f;        // from one floor to the next, for things standing on it
    const int NotWalkable = 1;

    // Each part has a plan next to this script, and its own folders for art and prefabs.
    static readonly string[,] Parts = { { "LivingRoom", "Living room" }, { "House", "House" } };

    static readonly HashSet<string> cutouts = new HashSet<string>();     // pictures with see-through parts

    [MenuItem("Tools/Zombie Game/Dress House")]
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

        var plans = new List<string[][]>();
        for (int i = 0; i < Parts.GetLength(0); i++) plans.Add(Read(Parts[i, 0]));
        string[][] plan = plans.SelectMany(p => p).ToArray();

        cutouts.Clear();
        foreach (string[] part in plan.Where(p => p[0] == "cutout")) cutouts.Add(part[1]);
        AssetDatabase.Refresh();
        for (int i = 0; i < Parts.GetLength(0); i++)
        {
            ImportArt(ArtFolder(Parts[i, 0]));
            if (!AssetDatabase.IsValidFolder(PrefabFolder + Parts[i, 0])) AssetDatabase.CreateFolder("Assets/Prefabs", Parts[i, 0]);
        }
        Dictionary<string, GameObject> prefabs = plan.Where(p => p[0] == "prop").Select(p => p[1]).Distinct()
            .ToDictionary(name => name, name => PropPrefab(name, plan));
        NetworkObject pile = PlankPilePrefab();
        StartWithNoPlanks();
        DressCast.Dress();
        DressGasCan();

        Scene scene = EditorSceneManager.OpenScene(HouseScene);
        GasRun run = Object.FindAnyObjectByType<GasRun>();
        if (run == null)
        {
            Debug.LogWarning("Run Add Gas Objective first, then this again.");
            return;
        }

        HideGrayBoxes(plan);
        DressMachines(plan);
        OpenWalls(plan);
        for (int i = 0; i < plans.Count; i++) Place(Parts[i, 1], plans[i], prefabs);
        PlaceLights(plan);
        HideThings(run, pile, plan);
        ClassicHouse.BakeNavMesh();     // so zombies walk around the furniture

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        // Reopening makes sure every network ID is saved.
        scene = EditorSceneManager.OpenScene(HouseScene);
        NetworkObject[] networked = Object.FindObjectsByType<NetworkObject>();
        foreach (NetworkObject item in networked) EditorUtility.SetDirty(item);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        // Two things sharing an ID, or one without, would break joining a game.
        IEnumerable<NetworkObject> saved = new[] { PlayerPath, CanPath, "Assets/Prefabs/Zombie.prefab", "Assets/Prefabs/ZombieBody.prefab" }
            .Select(path => AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<NetworkObject>());
        long[] ids = networked.Append(pile).Concat(saved).Select(Id).ToArray();
        if (ids.Contains(0) || ids.Distinct().Count() != ids.Length)
            Debug.LogError("Something is missing its network ID. Tell Claude before you press Play.");
        else
            Debug.Log("HOUSE READY: " + plan.Count(p => p[0] == "prop") + " things placed. Press Play and have a look around.");
    }

    static string[][] Read(string part)
    {
        return File.ReadAllLines("Assets/Scripts/Editor/" + part + ".txt")
            .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split('|')).ToArray();
    }

    static long Id(NetworkObject item) => new SerializedObject(item).FindProperty("GlobalObjectIdHash").longValue;

    // ---- Art ----

    static string ArtFolder(string part) => "Assets/Art/" + part;

    // Finds a file in any of the art folders.
    static string ArtPath(string file)
    {
        for (int i = 0; i < Parts.GetLength(0); i++)
        {
            string path = ArtFolder(Parts[i, 0]) + "/" + file;
            if (File.Exists(path)) return path;
        }
        return null;
    }

    static void ImportArt(string folder)
    {
        foreach (string file in Directory.GetFiles(folder))
        {
            string path = file.Replace('\\', '/');
            if (path.EndsWith(".png"))
            {
                var picture = (TextureImporter)AssetImporter.GetAtPath(path);
                bool shadow = path.Contains("SoftShadow");
                bool cutout = cutouts.Contains(Path.GetFileNameWithoutExtension(path));
                if (picture.filterMode == FilterMode.Point && picture.alphaIsTransparency == (shadow || cutout)) continue;   // done before
                picture.filterMode = FilterMode.Point;
                picture.wrapMode = shadow || cutout ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                picture.maxTextureSize = 512;
                picture.textureCompression = TextureImporterCompression.Uncompressed;
                picture.alphaIsTransparency = shadow || cutout;
                picture.SaveAndReimport();
            }
            else if (path.EndsWith(".obj"))
            {
                var model = (ModelImporter)AssetImporter.GetAtPath(path);
                if (model.materialImportMode == ModelImporterMaterialImportMode.None) continue;     // done before
                model.materialImportMode = ModelImporterMaterialImportMode.None;
                model.animationType = ModelImporterAnimationType.None;
                model.importNormals = ModelImporterNormals.Import;
                model.addCollider = false;
                model.SaveAndReimport();
            }
        }
    }

    static Material Paint(string name)
    {
        string path = Path.ChangeExtension(ArtPath(name + ".png"), ".mat");
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;

        material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        if (cutouts.Contains(name))
        {
            material.SetFloat("_AlphaClip", 1f);
            material.SetFloat("_Cutoff", 0.5f);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.EnableKeyword("_ALPHATEST_ON");
            material.SetOverrideTag("RenderType", "TransparentCutout");
            material.renderQueue = (int)RenderQueue.AlphaTest;
        }
        material.SetTexture("_BaseMap", Picture(name));
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Smoothness", 0f);

        Texture2D glow = Picture(name + "Glow");    // only the lamp has one
        if (glow != null)
        {
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            material.SetTexture("_EmissionMap", glow);
            material.SetColor("_EmissionColor", Color.white * 1.1f);
        }
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static Material ShadowMaterial()
    {
        string path = Path.ChangeExtension(ArtPath("SoftShadow.png"), ".mat");
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;

        material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        material.SetTexture("_BaseMap", Picture("SoftShadow"));
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Surface", 1f);          // see-through
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)RenderQueue.Transparent;
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static Texture2D Picture(string name)
    {
        string path = ArtPath(name + ".png");
        return path != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(path) : null;
    }

    // ---- Prefabs ----

    // An empty object with the model as a child, so you can swap the model without
    // touching anything else.
    static GameObject PropPrefab(string name, string[][] plan)
    {
        // It goes in the folder of the part that its art belongs to.
        string path = PrefabFolder + Path.GetFileName(Path.GetDirectoryName(ArtPath(name + ".obj"))) + "/" + name + ".prefab";
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (existing != null) return existing;

        var prop = new GameObject(name);
        GameObject model = Model(name, name, prop.transform);
        model.name = "Model";

        bool solid = false;
        foreach (string[] part in plan.Where(p => p[0] == "solid" && p[1] == name))
        {
            var box = prop.AddComponent<BoxCollider>();
            box.center = new Vector3(Number(part[2]), Number(part[3]), Number(part[4]));
            box.size = new Vector3(Number(part[5]), Number(part[6]), Number(part[7]));
            solid = true;
        }
        if (solid)
        {
            // Zombies go around it, never over it.
            var walk = prop.AddComponent<NavMeshModifier>();
            walk.overrideArea = true;
            walk.area = NotWalkable;
        }

        string[] shadow = plan.FirstOrDefault(p => p[0] == "shadow" && p[1] == name);
        if (shadow != null)
        {
            GameObject patch = GameObject.CreatePrimitive(PrimitiveType.Quad);
            patch.name = "Shadow";
            Object.DestroyImmediate(patch.GetComponent<Collider>());
            patch.transform.SetParent(prop.transform, false);
            patch.transform.localPosition = new Vector3(0f, 0.014f, 0f);
            patch.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            patch.transform.localScale = new Vector3(Number(shadow[2]), Number(shadow[3]), 1f);
            var renderer = patch.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = ShadowMaterial();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(prop, path);
        Object.DestroyImmediate(prop);
        return prefab;
    }

    static GameObject Model(string name, string picture, Transform parent)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(ArtPath(name + ".obj"));
        var model = (GameObject)PrefabUtility.InstantiatePrefab(source);
        model.transform.SetParent(parent, false);
        foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>())
        {
            if (cutouts.Contains(picture)) renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sharedMaterials = Enumerable.Repeat(Paint(picture), Mathf.Max(1, renderer.sharedMaterials.Length)).ToArray();
        }
        return model;
    }

    static NetworkObject PlankPilePrefab()
    {
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(PilePath);
        if (existing != null) return existing.GetComponent<NetworkObject>();

        Material wood = AssetDatabase.FindAssets("Plank t:Material", new[] { "Assets" })
            .Select(id => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(id)))
            .FirstOrDefault(m => m != null && m.name == "Plank");

        var pile = new GameObject("PlankPile") { layer = GameLayers.Body };
        var shape = pile.AddComponent<BoxCollider>();
        shape.center = new Vector3(0f, 0.08f, 0f);
        shape.size = new Vector3(1.1f, 0.16f, 0.35f);
        var boards = new GameObject[2];
        for (int i = 0; i < boards.Length; i++)
        {
            GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = "Plank";
            board.layer = GameLayers.Body;
            Object.DestroyImmediate(board.GetComponent<Collider>());
            board.transform.SetParent(pile.transform, false);
            board.transform.localPosition = new Vector3(0.03f * i, 0.04f + 0.06f * i, 0.02f * i);
            board.transform.localRotation = Quaternion.Euler(90f, 9f * i, 0f);
            board.transform.localScale = new Vector3(1.05f, 0.2f, 0.055f);
            if (wood != null) board.GetComponent<Renderer>().sharedMaterial = wood;
            boards[i] = board;
        }
        pile.AddComponent<NetworkObject>();
        var settings = new SerializedObject(pile.AddComponent<PlankPile>());
        SerializedProperty list = settings.FindProperty("boards");
        list.arraySize = boards.Length;
        for (int i = 0; i < boards.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = boards[i];
        settings.ApplyModifiedPropertiesWithoutUndo();

        PrefabUtility.SaveAsPrefabAsset(pile, PilePath);
        Object.DestroyImmediate(pile);

        // Saving again after import stores the prefab's permanent network ID.
        AssetDatabase.ImportAsset(PilePath, ImportAssetOptions.ForceUpdate);
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PilePath);
        EditorUtility.SetDirty(prefab.GetComponent<NetworkObject>());
        return PrefabUtility.SavePrefabAsset(prefab).GetComponent<NetworkObject>();
    }

    static void StartWithNoPlanks()
    {
        GameObject player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPath);
        var bag = new SerializedObject(player.GetComponent<PlankBag>());
        bag.FindProperty("startingPlanks").intValue = 0;
        bag.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.SavePrefabAsset(player);
    }

    // Closes the thin gaps where walls, floors and trim meet.
    static void ShowBothSides(Material material)
    {
        if (material.GetFloat("_Cull") == (float)CullMode.Off) return;
        material.SetFloat("_Cull", (float)CullMode.Off);
        material.doubleSidedGI = true;
        EditorUtility.SetDirty(material);
    }

    // ---- Things you hold ----

    static void DressGasCan()
    {
        GameObject can = PrefabUtility.LoadPrefabContents(CanPath);
        while (can.transform.childCount > 0) Object.DestroyImmediate(can.transform.GetChild(0).gameObject);
        GameObject model = Model("GasCan", "GasCan", can.transform);
        model.name = "Model";
        foreach (Transform part in model.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = can.layer;
        DressCast.SaveNetworkPrefab(can, CanPath);
    }

    // The grinder and the shop keep their own size and triggers under a new look.
    static void DressMachines(string[][] plan)
    {
        foreach (string[] part in plan.Where(p => p[0] == "dress"))
        {
            GameObject machine = GameObject.Find(part[1]);
            if (machine == null) continue;
            Transform old = machine.transform.Find("Model");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            machine.GetComponent<MeshRenderer>().enabled = false;
            Transform model = Model(part[2], part[2], machine.transform).transform;
            model.name = "Model";
            Vector3 size = machine.transform.localScale;
            model.localScale = new Vector3(1f / size.x, 1f / size.y, 1f / size.z);
            model.localPosition = new Vector3(0f, -0.5f, 0f);
            model.localRotation = Quaternion.Euler(0f, Number(part[3]), 0f);

            if (part.Length > 6) machine.transform.position = new Vector3(Number(part[4]), Number(part[5]), Number(part[6]));
            if (part.Length > 9)        // how wide, high and deep the solid part is
            {
                BoxCollider box = machine.GetComponents<BoxCollider>().First(b => !b.isTrigger);
                box.size = new Vector3(Number(part[7]) / size.x, Number(part[8]) / size.y, Number(part[9]) / size.z);
                box.center = new Vector3(0f, (box.size.y - 1f) / 2f, 0f);
            }
            if (part[2] == "ReaperStand") AddReaper(machine.GetComponent<Shop>(), model);
        }
    }

    // The cart behind the counter, and the merchant in it.
    static void AddReaper(Shop shop, Transform stand)
    {
        Model("ReaperCart", "ReaperCart", stand);
        Model("ReaperBody", "Reaper", stand);
        Transform head = Model("ReaperHead", "Reaper", stand).transform;
        head.localPosition = new Vector3(0f, 1.6f, -0.52f);
        foreach (GameObject glow in new[] { Model("ReaperFlames", "ReaperFire", stand), Model("ReaperEyes", "ReaperFire", head) })
            foreach (MeshRenderer renderer in glow.GetComponentsInChildren<MeshRenderer>()) renderer.shadowCastingMode = ShadowCastingMode.Off;
        foreach (string picture in new[] { "ReaperStand", "ReaperCart", "Reaper", "ReaperFire" }) ShowBothSides(Paint(picture));

        var reaper = new SerializedObject(stand.gameObject.AddComponent<Reaper>());
        reaper.FindProperty("shop").objectReferenceValue = shop;
        reaper.FindProperty("head").objectReferenceValue = head;
        reaper.ApplyModifiedPropertiesWithoutUndo();
    }

    // Where something came through a wall, the gray wall can't be solid any more.
    // The plan puts blocks back on both sides of the hole.
    static void OpenWalls(string[][] plan)
    {
        BoxCollider[] boxes = GameObject.Find(HouseName).GetComponentsInChildren<BoxCollider>(true);
        foreach (string[] part in plan.Where(p => p[0] == "open"))
        {
            Vector3 hole = new Vector3(Number(part[2]), Number(part[3]), Number(part[4]));
            foreach (BoxCollider box in boxes)
            {
                if (box.name != part[1]) continue;
                Vector3 away = box.transform.InverseTransformPoint(hole);
                if (Mathf.Abs(away.x) < 0.5f && Mathf.Abs(away.y) < 0.5f && Mathf.Abs(away.z) < 0.5f) box.enabled = false;
            }
        }
    }

    static Mesh MeshOf(string name) => AssetDatabase.LoadAllAssetsAtPath(ArtPath(name + ".obj")).OfType<Mesh>().First();

    // ---- The scene ----

    // They stay solid, so nothing about how the house plays changes.
    static void HideGrayBoxes(string[][] plan)
    {
        var names = new HashSet<string>(plan.Where(p => p[0] == "hide").Select(p => p[1]));
        foreach (MeshRenderer box in GameObject.Find(HouseName).GetComponentsInChildren<MeshRenderer>(true))
            if (names.Contains(box.name)) box.enabled = false;
    }

    static void Place(string groupName, string[][] plan, Dictionary<string, GameObject> prefabs)
    {
        GameObject furniture = GameObject.Find("Furniture");
        if (furniture == null) furniture = new GameObject("Furniture");
        Transform old = furniture.transform.Find(groupName);
        if (old != null) Object.DestroyImmediate(old.gameObject);
        Transform group = Group(groupName, furniture.transform);

        Transform shell = Group("Walls and floor", group);
        foreach (string[] part in plan.Where(p => p[0] == "piece"))
        {
            GameObject piece = Model(part[1], part[2], shell);
            ShowBothSides(Paint(part[2]));
            foreach (Transform child in piece.GetComponentsInChildren<Transform>())
                GameObjectUtility.SetStaticEditorFlags(child.gameObject, StaticEditorFlags.BatchingStatic);
        }

        foreach (string[] part in plan.Where(p => p[0] == "block"))
        {
            GameObject block = Group("Block", shell).gameObject;
            block.transform.position = new Vector3(Number(part[1]), Number(part[2]), Number(part[3]));
            block.AddComponent<BoxCollider>().size = new Vector3(Number(part[4]), Number(part[5]), Number(part[6]));
            var walk = block.AddComponent<NavMeshModifier>();
            walk.overrideArea = true;
            walk.area = NotWalkable;
        }

        // Stops people and thrown things, but bullets go through.
        foreach (string[] part in plan.Where(p => p[0] == "barrier"))
        {
            GameObject barrier = Group("Barrier", shell).gameObject;
            barrier.transform.position = new Vector3(Number(part[1]), Number(part[2]), Number(part[3]));
            barrier.AddComponent<BoxCollider>().size = new Vector3(Number(part[4]), Number(part[5]), Number(part[6]));
            barrier.layer = 2;
        }

        foreach (string[] part in plan.Where(p => p[0] == "prop"))
        {
            float height = Number(part[3]);
            Vector3 turn = new Vector3(part.Length > 6 ? Number(part[6]) : 0f, Number(part[5]), part.Length > 7 ? Number(part[7]) : 0f);
            var prop = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[part[1]]);
            prop.transform.SetParent(group, false);
            prop.transform.SetPositionAndRotation(
                new Vector3(Number(part[2]), FloorHeight + height, Number(part[4])), Quaternion.Euler(turn));

            // The soft shadow only makes sense for something standing on the floor.
            float aboveFloor = height > 2.5f ? height - UpstairsHeight : height;
            Transform shadow = prop.transform.Find("Shadow");
            if (shadow != null && (aboveFloor > 0.1f || turn.x != 0f || turn.z != 0f)) shadow.gameObject.SetActive(false);
        }
    }

    static Transform Group(string name, Transform parent)
    {
        Transform group = new GameObject(name).transform;
        group.SetParent(parent, false);
        return group;
    }

    static void PlaceLights(string[][] plan)
    {
        RetroLook look = Object.FindAnyObjectByType<RetroLook>();
        Transform lamps = look != null ? look.transform.Find("Lamps") : null;
        if (lamps == null) return;

        foreach (string[] part in plan.Where(p => p[0] == "light"))
        {
            Transform old = lamps.Find(part[1]);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            Light lamp = new GameObject(part[1]).AddComponent<Light>();
            lamp.transform.SetParent(lamps, false);
            lamp.transform.position = new Vector3(Number(part[2]), Number(part[3]), Number(part[4]));
            lamp.type = LightType.Point;
            lamp.color = new Color(Number(part[5]), Number(part[6]), Number(part[7]));
            lamp.intensity = Number(part[8]);
            lamp.range = Number(part[9]);
        }

        foreach (string[] part in plan.Where(p => p[0] == "flicker"))
        {
            Transform lamp = lamps.Find(part[1]);
            if (lamp != null && lamp.GetComponent<FlickerLight>() == null) lamp.gameObject.AddComponent<FlickerLight>();
        }
    }

    // A furnished room uses its own hiding places instead of the gray box one.
    static void HideThings(GasRun run, NetworkObject pile, string[][] plan)
    {
        string[][] here = plan.Where(p => p[0] == "spot").ToArray();
        Vector3[] spots = File.ReadAllLines(HousePlanPath).Select(line => line.Split('|'))
            .Where(p => p[0] == "spot" && here.All(h => h[1] != p[1])).Concat(here)
            .Select(p => new Vector3(Number(p[2]), Number(p[3]), Number(p[4]))).ToArray();

        var settings = new SerializedObject(run);
        settings.FindProperty("plankPilePrefab").objectReferenceValue = pile;
        SerializedProperty places = settings.FindProperty("hidingPlaces");
        places.arraySize = spots.Length;
        for (int i = 0; i < spots.Length; i++) places.GetArrayElementAtIndex(i).vector3Value = spots[i];
        settings.ApplyModifiedPropertiesWithoutUndo();
    }

    static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
}

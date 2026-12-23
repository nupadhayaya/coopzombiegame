using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Dresses the SoloTest scene as the show home: painted textures, porch lamps and
// the RetroLook settings.
public static class ShowHomeLook
{
    const string ScenePath = "Assets/Scenes/SoloTest.unity";
    const string ArtFolder = "Assets/Art/ShowHome";
    const float SidingSize = 2.6f;      // meters covered by one copy of the siding
    const float LotSize = 4f;           // the same for the ground

    [MenuItem("Tools/Zombie Game/Add Show Home Look")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("Stop Play mode first, then run this again.");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Scene scene = EditorSceneManager.OpenScene(ScenePath);
        GameObject house = GameObject.Find("TestHouse");
        if (house == null)
        {
            Debug.LogWarning("Run Add Test House first.");
            return;
        }
        if (Object.FindAnyObjectByType<RetroLook>() != null)
        {
            Debug.LogWarning("The look is already here. Delete ShowHomeLook first to rebuild it.");
            return;
        }

        Texture2D siding = Import("Siding");
        Texture2D lot = Import("Lot");
        Texture2D wood = Import("PlankWood");

        foreach (Renderer piece in house.GetComponentsInChildren<Renderer>())
        {
            // Each size of wall needs its own material, so the siding isn't stretched.
            Vector3 size = piece.transform.localScale;
            string name = "Siding " + Mathf.RoundToInt(size.x * 10f) + "x" + Mathf.RoundToInt(size.y * 10f);
            piece.sharedMaterial = Paint(name, siding, new Vector2(size.x, size.y) / SidingSize);
        }

        GameObject floor = GameObject.Find("Floor");
        if (floor != null)
        {
            Vector3 size = floor.transform.localScale * 10f;    // a plane is 10 m wide
            floor.GetComponent<Renderer>().sharedMaterial = Paint("Lot", lot, new Vector2(size.x, size.z) / LotSize);
        }

        MakeOldMaterialsMatte(wood);
        AddLook();

        // Fog has to be on in the saved scene, or Unity leaves it out of builds.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("SHOW HOME LOOK READY: press Play, then L to compare with the old look.");
    }

    static Texture2D Import(string name)
    {
        string path = ArtFolder + "/" + name + ".png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.filterMode = FilterMode.Point;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.maxTextureSize = 256;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Material Paint(string name, Texture2D texture, Vector2 repeat)
    {
        string path = ArtFolder + "/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }

        material.SetTexture("_BaseMap", texture);
        material.SetTextureScale("_BaseMap", repeat);
        material.SetFloat("_Smoothness", 0f);
        EditorUtility.SetDirty(material);
        return material;
    }

    // Shiny surfaces look like plastic. Nothing in this style is shiny.
    static void MakeOldMaterialsMatte(Texture2D wood)
    {
        foreach (string id in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Prefabs" }))
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(id));
            if (!material.HasProperty("_Smoothness")) continue;
            material.SetFloat("_Smoothness", 0f);
            if (material.name == "Plank")
            {
                material.SetTexture("_BaseMap", wood);
                material.SetColor("_BaseColor", Color.white);
            }
            EditorUtility.SetDirty(material);
        }
    }

    static void AddLook()
    {
        GameObject look = new GameObject("ShowHomeLook");
        Transform lamps = new GameObject("Lamps").transform;
        lamps.SetParent(look.transform, false);

        // Every doorway gets a porch lamp outside, aimed down and away.
        foreach (Barricade door in Object.FindObjectsByType<Barricade>())
        {
            Vector3 outward = door.transform.position;
            outward.y = 0f;
            outward = Vector3.Dot(outward, door.transform.forward) > 0f ? door.transform.forward : -door.transform.forward;

            Light porch = Lamp(lamps, "PorchLamp", door.transform.position + Vector3.up * 2.45f + outward * 0.35f,
                new Color(1f, 0.55f, 0.18f), 18f, 14f);
            porch.type = LightType.Spot;
            porch.spotAngle = 125f;
            porch.innerSpotAngle = 50f;
            porch.shadows = LightShadows.Hard;
            porch.transform.rotation = Quaternion.LookRotation(outward + Vector3.down * 0.75f);

            // A weaker glow that lights the wall around the door.
            Lamp(lamps, "PorchGlow", door.transform.position + Vector3.up * 2.3f + outward * 1.1f,
                new Color(1f, 0.55f, 0.18f), 4f, 8f);
        }

        // One cheap bulb inside.
        Lamp(lamps, "RoomBulb", new Vector3(0f, 2.4f, 0.8f), new Color(1f, 0.82f, 0.55f), 4.5f, 9f);

        Light sun = null;
        foreach (Light light in Object.FindObjectsByType<Light>())
            if (light.type == LightType.Directional) sun = light;

        var settings = new SerializedObject(look.AddComponent<RetroLook>());
        settings.FindProperty("sun").objectReferenceValue = sun;
        settings.FindProperty("lamps").objectReferenceValue = lamps.gameObject;
        settings.ApplyModifiedPropertiesWithoutUndo();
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
}

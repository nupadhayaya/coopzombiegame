using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Puts the crew, the zombies, the pistol and the blood together from the models and
// pictures in Assets/Art/Cast. To change how someone looks, edit their picture there.
// Run this again only after a new model arrives. It never touches a scene.
public static class DressCast
{
    const string Art = "Assets/Art/Cast/";
    const string PlayerPath = "Assets/Prefabs/Player.prefab";
    const string ZombiePath = "Assets/Prefabs/Zombie.prefab";
    const string BodyPath = "Assets/Prefabs/ZombieBody.prefab";
    const string EffectsPath = "Assets/Resources/Effects.prefab";

    // The order of Bone. Left and right share a model.
    static readonly string[] Parts =
    {
        "Hips", "Torso", "Head", "Jaw", "Arm", "Fore", "Hand", "Arm", "Fore", "Hand", "Leg", "Shin", "Foot", "Leg", "Shin", "Foot"
    };

    static readonly HashSet<string> cutouts = new HashSet<string>
    {
        "BloodSplat1", "BloodSplat2", "BloodSplat3", "BloodDrop", "Wound", "Gash", "BulletHole", "MuzzleFlash"
    };

    [MenuItem("Tools/Zombie Game/Dress Characters")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("Stop Play mode first, then run this again.");
            return;
        }
        Dress();

        long[] ids = new[] { PlayerPath, ZombiePath, BodyPath }
            .Select(path => new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<NetworkObject>()).FindProperty("GlobalObjectIdHash").longValue)
            .ToArray();
        if (ids.Contains(0) || ids.Distinct().Count() != ids.Length)
            Debug.LogError("Something is missing its network ID. Tell Claude before you press Play.");
        else
            Debug.Log("CHARACTERS READY: " + CountOutfits("Crew") + " people, " + CountOutfits("Zombie") + " zombies. Press Play and have a look.");
    }

    public static void Dress()
    {
        AssetDatabase.Refresh();
        ImportArt();
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        MakeEffects();
        DressPlayer();
        DressZombie();
        DressBody();
        AssetDatabase.SaveAssets();
    }

    // ---- Art ----

    static void ImportArt()
    {
        RetroImport.Check();
        foreach (string file in Directory.GetFiles(Art))
        {
            string path = file.Replace('\\', '/');
            if (path.EndsWith(".png"))
            {
                var picture = (TextureImporter)AssetImporter.GetAtPath(path);
                bool cutout = cutouts.Contains(Path.GetFileNameWithoutExtension(path));
                if (picture.filterMode == FilterMode.Point && picture.alphaIsTransparency == cutout) continue;      // done before
                picture.filterMode = FilterMode.Point;
                picture.wrapMode = TextureWrapMode.Clamp;
                picture.maxTextureSize = 512;
                picture.textureCompression = TextureImporterCompression.Uncompressed;
                picture.alphaIsTransparency = cutout;
                picture.SaveAndReimport();
            }
            else if (path.EndsWith(".obj"))
            {
                var model = (ModelImporter)AssetImporter.GetAtPath(path);
                if (model.materialImportMode == ModelImporterMaterialImportMode.None && model.isReadable) continue;     // done before
                model.materialImportMode = ModelImporterMaterialImportMode.None;
                model.animationType = ModelImporterAnimationType.None;
                model.importNormals = ModelImporterNormals.Import;
                model.addCollider = false;
                model.isReadable = true;        // so wounds can find the skin
                model.SaveAndReimport();
            }
        }
    }

    static Mesh Shape(string name)
    {
        string path = Art + name + ".obj";
        return File.Exists(path) ? AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().First() : null;
    }

    // A left hand or foot of its own if there is one (the Tweaker's shoes don't match).
    static Mesh Side(string name, int part)
    {
        string own = name + (Bone)part;
        return File.Exists(Art + own + ".obj") ? Shape(own) : Shape(name + Parts[part]);
    }

    static Material Paint(string name)
    {
        string path = Art + name + ".mat";
        Material paint = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (paint != null) return paint;

        // The flash glows by itself. Everything else needs light on it.
        paint = new Material(Shader.Find("Universal Render Pipeline/" + (name == "MuzzleFlash" ? "Unlit" : "Lit")));
        paint.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Art + name + ".png"));
        paint.SetColor("_BaseColor", Color.white);
        paint.SetFloat("_Smoothness", name.StartsWith("Blood") || name == "Wound" || name == "Gash" ? 0.45f : 0f);     // wet
        if (cutouts.Contains(name))
        {
            paint.SetFloat("_AlphaClip", 1f);
            paint.SetFloat("_Cutoff", 0.5f);
            paint.SetFloat("_Cull", (float)CullMode.Off);
            paint.EnableKeyword("_ALPHATEST_ON");
            paint.SetOverrideTag("RenderType", "TransparentCutout");
            paint.renderQueue = (int)RenderQueue.AlphaTest;
        }

        Texture2D glow = AssetDatabase.LoadAssetAtPath<Texture2D>(Art + name + "Glow.png");     // zombie eyes
        if (glow != null)
        {
            paint.EnableKeyword("_EMISSION");
            paint.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            paint.SetTexture("_EmissionMap", glow);
            paint.SetColor("_EmissionColor", Color.white * 0.8f);
        }
        AssetDatabase.CreateAsset(paint, path);
        return paint;
    }

    static int CountOutfits(string who)
    {
        int count = 0;
        while (File.Exists(Art + who + (count + 1) + ".png")) count++;
        return count;
    }

    // ---- Building ----

    static GameObject Piece(string name, Transform parent, string shape, string paint)
    {
        GameObject piece = new GameObject(name) { layer = parent.gameObject.layer };
        piece.transform.SetParent(parent, false);
        piece.AddComponent<MeshFilter>().sharedMesh = shape != null ? Shape(shape) : null;
        piece.AddComponent<MeshRenderer>().sharedMaterial = paint != null ? Paint(paint) : null;
        return piece;
    }

    static Transform Group(string name, Transform parent)
    {
        Transform old = parent.Find(name);
        if (old != null) Object.DestroyImmediate(old.gameObject);
        Transform group = new GameObject(name) { layer = parent.gameObject.layer }.transform;
        group.SetParent(parent, false);
        return group;
    }

    // One skeleton that can wear any of the outfits.
    static BodyLooks NewBody(GameObject owner, string who, Vector3 feet, float size)
    {
        Transform model = Group("Model", owner.transform);
        model.localPosition = feet;
        model.localScale = Vector3.one * size;

        var bones = new Transform[BodyRig.Bones];
        for (int i = 0; i < bones.Length; i++)
        {
            int parent = BodyRig.ParentOf(i);
            bones[i] = Piece(((Bone)i).ToString(), parent < 0 ? model : bones[parent], null, null).transform;
            bones[i].localPosition = BodyRig.RestOf(i);
        }
        bones[(int)Bone.HandL].localScale = new Vector3(-1f, 1f, 1f);      // a right hand in a mirror

        var looks = new SerializedObject(model.gameObject.AddComponent<BodyLooks>());
        SerializedProperty list = looks.FindProperty("bones");
        list.arraySize = bones.Length;
        for (int i = 0; i < bones.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = bones[i];

        SerializedProperty outfits = looks.FindProperty("outfits");
        outfits.arraySize = CountOutfits(who);
        for (int o = 0; o < outfits.arraySize; o++)
        {
            string name = who + (o + 1);
            SerializedProperty outfit = outfits.GetArrayElementAtIndex(o);
            outfit.FindPropertyRelative("name").stringValue = name;
            outfit.FindPropertyRelative("paint").objectReferenceValue = Paint(name);
            SerializedProperty parts = outfit.FindPropertyRelative("parts");
            parts.arraySize = Parts.Length;
            for (int i = 0; i < Parts.Length; i++) parts.GetArrayElementAtIndex(i).objectReferenceValue = Side(name, i);
        }

        if (who == "Zombie")
        {
            looks.FindProperty("armStump").objectReferenceValue = Shape("StumpArm");
            looks.FindProperty("legStump").objectReferenceValue = Shape("StumpLeg");
            looks.FindProperty("neckStump").objectReferenceValue = Shape("StumpNeck");
            looks.FindProperty("stumpPaint").objectReferenceValue = Paint("StumpArm");
        }
        looks.ApplyModifiedPropertiesWithoutUndo();
        return model.GetComponent<BodyLooks>();
    }

    static PistolModel NewPistol(Transform parent)
    {
        Transform pistol = Group("Pistol", parent);
        Piece("Frame", pistol, "PistolFrame", "Pistol");
        GameObject slide = Piece("Slide", pistol, "PistolSlide", "Pistol");
        GameObject magazine = Piece("Magazine", pistol, "PistolMag", "Pistol");
        magazine.transform.localPosition = new Vector3(0f, -0.005f, -0.046f);

        var model = new SerializedObject(pistol.gameObject.AddComponent<PistolModel>());
        model.FindProperty("slide").objectReferenceValue = slide.transform;
        model.FindProperty("magazine").objectReferenceValue = magazine;
        model.ApplyModifiedPropertiesWithoutUndo();
        return pistol.GetComponent<PistolModel>();
    }

    static T Ensure<T>(GameObject owner) where T : Component
    {
        T found = owner.GetComponent<T>();
        return found != null ? found : owner.AddComponent<T>();
    }

    static void DressPlayer()
    {
        GameObject player = PrefabUtility.LoadPrefabContents(PlayerPath);
        player.GetComponent<MeshRenderer>().enabled = false;
        BodyLooks body = NewBody(player, "Crew", new Vector3(0f, -1f, 0f), 1.06f);

        // The gun everyone else sees, in the character's own hand.
        PistolModel held = NewPistol(body.Bones[(int)Bone.HandR]);
        held.transform.localPosition = PistolModel.InHand;
        held.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

        var crew = new SerializedObject(Ensure<CrewAnimator>(player));
        crew.FindProperty("looks").objectReferenceValue = body;
        crew.FindProperty("pistol").objectReferenceValue = held;
        crew.ApplyModifiedPropertiesWithoutUndo();

        // Your own hands, which only you see. They replace the old gun with a hand stuck to it.
        Transform eyes = player.GetComponentInChildren<Camera>(true).transform;
        Transform old = eyes.Find("Pistol");
        if (old != null) Object.DestroyImmediate(old.gameObject);

        Transform hands = eyes.Find("Hands");
        if (hands == null) hands = Group("Hands", eyes);
        while (hands.childCount > 0) Object.DestroyImmediate(hands.GetChild(0).gameObject);
        var view = new SerializedObject(Ensure<GunView>(hands.gameObject));     // keeps the settings you changed
        view.FindProperty("pistol").objectReferenceValue = NewPistol(hands);
        foreach (string part in new[] { "handL", "handR", "foreL", "foreR" })
            view.FindProperty(part).objectReferenceValue = Piece(part, hands, null, null).GetComponent<MeshFilter>();
        hands.Find("handL").localScale = new Vector3(-1f, 1f, 1f);
        view.ApplyModifiedPropertiesWithoutUndo();

        SaveNetworkPrefab(player, PlayerPath);
    }

    static void DressZombie()
    {
        GameObject zombie = PrefabUtility.LoadPrefabContents(ZombiePath);
        RemoveOldShapes(zombie);
        NewBody(zombie, "Zombie", Vector3.zero, 1f);
        Ensure<ZombieAnimator>(zombie);
        SaveNetworkPrefab(zombie, ZombiePath);
    }

    static void DressBody()
    {
        GameObject body = PrefabUtility.LoadPrefabContents(BodyPath);
        RemoveOldShapes(body);
        NewBody(body, "Zombie", new Vector3(0f, -0.9f, 0f), 1f);
        body.GetComponent<CapsuleCollider>().radius = 0.17f;       // thinner, so it lies on the floor and not above it
        SaveNetworkPrefab(body, BodyPath);
    }

    // The gray boxes from the first version.
    static void RemoveOldShapes(GameObject owner)
    {
        foreach (string name in new[] { "Head", "Torso", "LeftArm", "RightArm" })
        {
            Transform old = owner.transform.Find(name);
            if (old != null) Object.DestroyImmediate(old.gameObject);
        }
    }

    // Saving again after import keeps the prefab's permanent network ID.
    public static void SaveNetworkPrefab(GameObject contents, string path)
    {
        PrefabUtility.SaveAsPrefabAsset(contents, path);
        PrefabUtility.UnloadPrefabContents(contents);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        EditorUtility.SetDirty(prefab.GetComponent<NetworkObject>());
        PrefabUtility.SavePrefabAsset(prefab);
    }

    static void MakeEffects()
    {
        bool isNew = AssetDatabase.LoadAssetAtPath<GameObject>(EffectsPath) == null;
        GameObject made = isNew ? new GameObject("Effects") : PrefabUtility.LoadPrefabContents(EffectsPath);
        var effects = new SerializedObject(Ensure<Effects>(made));

        SerializedProperty splats = effects.FindProperty("splats");
        splats.arraySize = 3;
        for (int i = 0; i < 3; i++) splats.GetArrayElementAtIndex(i).objectReferenceValue = Paint("BloodSplat" + (i + 1));
        effects.FindProperty("drop").objectReferenceValue = Paint("BloodDrop");
        effects.FindProperty("wound").objectReferenceValue = Paint("Wound");
        effects.FindProperty("exitWound").objectReferenceValue = Paint("Gash");
        effects.FindProperty("bulletHole").objectReferenceValue = Paint("BulletHole");
        effects.FindProperty("flash").objectReferenceValue = Paint("MuzzleFlash");
        effects.FindProperty("chunk").objectReferenceValue = Shape("Chunk1");
        effects.FindProperty("chunkPaint").objectReferenceValue = Paint("Chunk1");
        effects.FindProperty("casing").objectReferenceValue = Shape("Casing");
        effects.FindProperty("casingPaint").objectReferenceValue = Paint("Casing");
        effects.FindProperty("howl").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Howl.wav");
        effects.FindProperty("pop").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Pop.wav");
        effects.ApplyModifiedPropertiesWithoutUndo();

        PrefabUtility.SaveAsPrefabAsset(made, EffectsPath);
        if (isNew) Object.DestroyImmediate(made);
        else PrefabUtility.UnloadPrefabContents(made);
    }
}

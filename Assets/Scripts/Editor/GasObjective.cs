using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Adds the gas cans and the van's engine to the ShowHome scene. Run Build Classic
// House first.
public static class GasObjective
{
    const string HouseScene = "Assets/Scenes/ShowHome.unity";
    const string CanPath = "Assets/Prefabs/GasCan.prefab";
    const string PlanPath = "Assets/Scripts/Editor/ClassicHouse.txt";
    const string ArtFolder = "Assets/Art/ShowHome";
    const string VanName = "EscapeVan";

    [MenuItem("Tools/Zombie Game/Add Gas Objective")]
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

        NetworkObject can = BuildCan();
        Scene scene = EditorSceneManager.OpenScene(HouseScene);
        GameObject old = GameObject.Find(VanName);
        if (old != null) Object.DestroyImmediate(old);

        var spots = new List<Vector3>();
        Vector3 vanPosition = Vector3.zero;
        foreach (string line in File.ReadAllLines(PlanPath))
        {
            string[] part = line.Split('|');
            if (part[0] == "spot") spots.Add(Position(part));
            if (part[0] == "van") vanPosition = Position(part);
        }

        var van = new GameObject(VanName);
        van.transform.position = vanPosition;
        van.AddComponent<NetworkObject>();
        var run = new SerializedObject(van.AddComponent<GasRun>());
        run.FindProperty("canPrefab").objectReferenceValue = can;
        SerializedProperty places = run.FindProperty("hidingPlaces");
        places.arraySize = spots.Count;
        for (int i = 0; i < spots.Count; i++) places.GetArrayElementAtIndex(i).vector3Value = spots[i];
        run.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        // Reopening lets Netcode give the van its permanent network ID.
        scene = EditorSceneManager.OpenScene(HouseScene);
        NetworkObject[] networked = Object.FindObjectsByType<NetworkObject>();
        foreach (NetworkObject item in networked) EditorUtility.SetDirty(item);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        long[] ids = networked.Append(can).Select(Id).ToArray();
        if (ids.Contains(0) || ids.Distinct().Count() != ids.Length)
            Debug.LogError("Something is missing its network ID. Tell Claude before you press Play.");
        else
            Debug.Log("GAS OBJECTIVE READY: " + spots.Count + " hiding places. Press Play, Host, then X to start the waves.");
    }

    static long Id(NetworkObject item) => new SerializedObject(item).FindProperty("GlobalObjectIdHash").longValue;

    static NetworkObject BuildCan()
    {
        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(CanPath);
        if (existing != null) return existing.GetComponent<NetworkObject>();

        Material red = Paint("Gas red", new Color(0.72f, 0.09f, 0.06f));
        Material dark = Paint("Gas dark", new Color(0.12f, 0.11f, 0.10f));

        var can = new GameObject("GasCan");
        var shape = can.AddComponent<BoxCollider>();
        shape.size = new Vector3(0.42f, 0.5f, 0.24f);
        Part("Can", can.transform, new Vector3(0f, -0.02f, 0f), new Vector3(0.42f, 0.46f, 0.24f), red);
        Part("Handle", can.transform, new Vector3(0.04f, 0.29f, 0f), new Vector3(0.26f, 0.05f, 0.06f), dark);
        Part("HandlePost", can.transform, new Vector3(0.15f, 0.24f, 0f), new Vector3(0.05f, 0.09f, 0.06f), dark);
        Part("HandlePost", can.transform, new Vector3(-0.07f, 0.24f, 0f), new Vector3(0.05f, 0.09f, 0.06f), dark);
        Part("Spout", can.transform, new Vector3(-0.17f, 0.27f, 0f), new Vector3(0.07f, 0.13f, 0.07f), dark);
        foreach (Transform part in can.GetComponentsInChildren<Transform>()) part.gameObject.layer = GameLayers.Body;

        Rigidbody body = can.AddComponent<Rigidbody>();
        body.mass = 20f;
        body.angularDamping = 1f;
        can.AddComponent<NetworkObject>();
        can.AddComponent<NetworkTransform>();
        can.AddComponent<NetworkRigidbody>();

        // Held low and to the right, so it doesn't block your view.
        var carry = new SerializedObject(can.AddComponent<CarryBox>());
        carry.FindProperty("holdOffset").vector3Value = new Vector3(0.45f, 0f, 1f);
        carry.ApplyModifiedPropertiesWithoutUndo();
        can.AddComponent<GasCan>();

        PrefabUtility.SaveAsPrefabAsset(can, CanPath);
        Object.DestroyImmediate(can);

        // Saving again after import stores the prefab's permanent network ID.
        AssetDatabase.ImportAsset(CanPath, ImportAssetOptions.ForceUpdate);
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CanPath);
        EditorUtility.SetDirty(prefab.GetComponent<NetworkObject>());
        return PrefabUtility.SavePrefabAsset(prefab).GetComponent<NetworkObject>();
    }

    static void Part(string name, Transform parent, Vector3 position, Vector3 size, Material material)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        Object.DestroyImmediate(part.GetComponent<Collider>());
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = size;
        part.GetComponent<Renderer>().sharedMaterial = material;
    }

    static Material Paint(string name, Color color)
    {
        string path = ArtFolder + "/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", 0f);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static Vector3 Position(string[] part)
    {
        return new Vector3(Number(part[2]), Number(part[3]), Number(part[4]));
    }

    static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
}

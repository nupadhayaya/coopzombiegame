using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Adds things to vault and climb to the open scene, for tuning movement.
public static class ParkourCourse
{
    [MenuItem("Tools/Zombie Game/Add Parkour Course")]
    public static void Build()
    {
        if (GameObject.Find("ParkourCourse") != null)
        {
            Debug.LogWarning("The parkour course is already here. Delete it first to rebuild it.");
            return;
        }

        var paint = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Wall.mat");
        Transform course = new GameObject("ParkourCourse").transform;

        // A running lane with three hurdles.
        Block(course, paint, "Hurdle", new Vector3(12f, 0f, -6f), new Vector3(4f, 0.9f, 0.3f));
        Block(course, paint, "Hurdle", new Vector3(12f, 0f, -1f), new Vector3(4f, 0.9f, 0.3f));
        Block(course, paint, "Hurdle", new Vector3(12f, 0f, 4f), new Vector3(4f, 1.2f, 0.3f));

        // A crate, then a roof.
        Block(course, paint, "Crate", new Vector3(12f, 0f, 10f), new Vector3(2.5f, 1.1f, 2.5f));
        Block(course, paint, "Roof", new Vector3(12f, 0f, 15f), new Vector3(6f, 2.1f, 5f));

        // Too tall to climb from the ground: jump, then hold Space to grab the edge.
        Block(course, paint, "TallWall", new Vector3(-14f, 0f, 10f), new Vector3(5f, 3f, 1.5f));

        foreach (NavMeshSurface surface in Object.FindObjectsByType<NavMeshSurface>())
        {
            if (surface.navMeshData == null) continue;
            surface.UpdateNavMesh(surface.navMeshData);
            EditorUtility.SetDirty(surface.navMeshData);
        }

        EditorSceneManager.MarkSceneDirty(course.gameObject.scene);
        Debug.Log("PARKOUR COURSE READY");
    }

    static void Block(Transform parent, Material material, string name, Vector3 ground, Vector3 size)
    {
        GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = name;
        block.transform.SetParent(parent, false);
        block.transform.position = ground + Vector3.up * size.y * 0.5f;
        block.transform.localScale = size;
        if (material != null) block.GetComponent<Renderer>().sharedMaterial = material;
    }
}

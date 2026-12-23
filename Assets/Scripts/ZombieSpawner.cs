using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

// Milestone 2 test controls. Host only: Z spawns one zombie, X keeps 30 alive.
public class ZombieSpawner : MonoBehaviour
{
    [SerializeField] NetworkObject zombiePrefab;
    [SerializeField] int hordeSize = 30;
    [SerializeField] float spawnDistance = 16f;
    [SerializeField] float timeBetweenSpawns = 0.1f;

    bool horde;
    float nextSpawnAt;
    float smoothedFrame = 1f / 60f;
    float worstFrame;
    float shownWorstFrame;
    float worstResetAt;

    void Update()
    {
        TrackFrameRate();

        NetworkManager net = NetworkManager.Singleton;
        if (net == null || !net.IsListening || !net.IsServer)
        {
            horde = false;
            return;
        }

        if (Input.GetKeyDown(KeyCode.Z)) SpawnOne();
        if (Input.GetKeyDown(KeyCode.X)) SetHorde(!horde);

        if (horde && Zombie.Alive.Count < hordeSize && Time.time >= nextSpawnAt)
        {
            nextSpawnAt = Time.time + timeBetweenSpawns;
            SpawnOne();
        }
    }

    public void SetHorde(bool on) => horde = on;

    public void SpawnOne()
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            Vector2 circle = Random.insideUnitCircle.normalized * spawnDistance;
            Vector3 point = transform.position + new Vector3(circle.x, 0f, circle.y);
            if (!NavMesh.SamplePosition(point, out NavMeshHit hit, 3f, NavMesh.AllAreas)) continue;

            NetworkManager.Singleton.SpawnManager.InstantiateAndSpawn(zombiePrefab,
                position: hit.position, rotation: Quaternion.LookRotation(-new Vector3(circle.x, 0f, circle.y)));
            return;
        }
        Debug.LogWarning("No walkable spot found to spawn a zombie.");
    }

    void TrackFrameRate()
    {
        float frame = Time.unscaledDeltaTime;
        smoothedFrame = Mathf.Lerp(smoothedFrame, frame, 0.05f);
        worstFrame = Mathf.Max(worstFrame, frame);
        if (Time.unscaledTime < worstResetAt) return;
        shownWorstFrame = worstFrame;
        worstFrame = 0f;
        worstResetAt = Time.unscaledTime + 2f;
    }

    void OnGUI()
    {
        NetworkManager net = NetworkManager.Singleton;
        if (net == null || !net.IsListening) return;

        GUILayout.BeginArea(new Rect(Screen.width - 260, 20, 240, 130), GUI.skin.box);
        GUILayout.Label("Zombies " + Zombie.Alive.Count + "   Bodies " + ZombieBody.All.Count);
        GUILayout.Label("FPS " + Mathf.RoundToInt(1f / Mathf.Max(smoothedFrame, 0.0001f))
            + "   lowest " + Mathf.RoundToInt(1f / Mathf.Max(shownWorstFrame, 0.0001f)));
        if (net.IsServer)
        {
            GUILayout.Label("Z: spawn one zombie");
            GUILayout.Label("X: 30-zombie test " + (horde ? "(ON)" : "(off)"));
        }
        GUILayout.EndArea();
    }
}

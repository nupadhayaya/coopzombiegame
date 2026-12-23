using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

// Test controls, host only: Z spawns one zombie, X starts waves with a break
// between them, B keeps 30 alive for speed tests.
public class ZombieSpawner : MonoBehaviour
{
    [SerializeField] NetworkObject zombiePrefab;
    [SerializeField] int hordeSize = 30;
    [SerializeField] float spawnDistance = 16f;
    [SerializeField] float timeBetweenSpawns = 0.1f;
    [SerializeField] Transform[] spawnPoints;           // leave empty to use a circle around this object

    [Header("Waves")]
    [SerializeField] int firstWaveSize = 6;
    [SerializeField] int extraPerWave = 3;
    [SerializeField] int biggestWave = 20;              // bodies start vanishing past 20
    [SerializeField] float waveSpawnGap = 0.8f;
    [SerializeField] float breakSeconds = 30f;          // time to haul bodies and shop

    bool horde;
    bool waves;
    bool onBreak;
    int wave;
    int leftToSpawn;
    int rushLeft;           // extra zombies on top of the wave
    float nextWaveAt;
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
            waves = false;
            rushLeft = 0;
            return;
        }

        if (Input.GetKeyDown(KeyCode.Z)) SpawnOne();
        if (Input.GetKeyDown(KeyCode.X)) SetWaves(!waves);
        if (Input.GetKeyDown(KeyCode.B)) SetHorde(!horde);

        if (waves) RunWaves();

        if (rushLeft > 0 && Zombie.Alive.Count < hordeSize && Time.time >= nextSpawnAt)
        {
            nextSpawnAt = Time.time + waveSpawnGap;
            if (SpawnOne()) rushLeft--;
        }

        if (horde && Zombie.Alive.Count < hordeSize && Time.time >= nextSpawnAt)
        {
            nextSpawnAt = Time.time + timeBetweenSpawns;
            SpawnOne();
        }
    }

    public void SetHorde(bool on)
    {
        horde = on;
        if (on) waves = false;
    }

    public void SetWaves(bool on)
    {
        waves = on;
        if (!on) return;
        horde = false;
        wave = 0;
        StartNextWave();
    }

    // How many waves are completely dead since you pressed X.
    public int WavesCleared => !waves ? 0 : onBreak ? wave : wave - 1;

    // The van's engine calls this. It works even if waves are off.
    public void Rush(int count) => rushLeft += count;

    public void StopAll()
    {
        horde = false;
        waves = false;
        rushLeft = 0;
    }

    void StartNextWave()
    {
        wave++;
        onBreak = false;
        leftToSpawn = Mathf.Min(firstWaveSize + extraPerWave * (wave - 1), biggestWave);
    }

    void RunWaves()
    {
        if (onBreak)
        {
            if (Time.time >= nextWaveAt) StartNextWave();
        }
        else if (leftToSpawn > 0)
        {
            if (Time.time < nextSpawnAt) return;
            nextSpawnAt = Time.time + waveSpawnGap;
            if (SpawnOne()) leftToSpawn--;
        }
        else if (Zombie.Alive.Count == 0)
        {
            // The break only starts once every zombie in the wave is dead.
            onBreak = true;
            nextWaveAt = Time.time + breakSeconds;
        }
    }

    public bool SpawnOne()
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            Vector3 point = SpawnSpot();
            if (!NavMesh.SamplePosition(point, out NavMeshHit hit, 3f, NavMesh.AllAreas)) continue;

            NetworkManager.Singleton.SpawnManager.InstantiateAndSpawn(zombiePrefab,
                position: hit.position, rotation: Quaternion.LookRotation(FlatDirection(transform.position - hit.position)));
            return true;
        }
        Debug.LogWarning("No walkable spot found to spawn a zombie.");
        return false;
    }

    Vector3 SpawnSpot()
    {
        if (spawnPoints != null && spawnPoints.Length > 0)
        {
            Vector2 spread = Random.insideUnitCircle * 1.5f;
            return spawnPoints[Random.Range(0, spawnPoints.Length)].position + new Vector3(spread.x, 0f, spread.y);
        }

        Vector2 circle = Random.insideUnitCircle.normalized * spawnDistance;
        return transform.position + new Vector3(circle.x, 0f, circle.y);
    }

    static Vector3 FlatDirection(Vector3 direction)
    {
        direction.y = 0f;
        return direction.sqrMagnitude > 0.01f ? direction : Vector3.forward;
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
        if (JoinMenu.Paused || net == null || !net.IsListening) return;

        GUILayout.BeginArea(new Rect(Screen.width - 260, 20, 240, 150), GUI.skin.box);
        GUILayout.Label("Zombies " + Zombie.Alive.Count + "   Bodies " + ZombieBody.All.Count);
        GUILayout.Label("FPS " + Mathf.RoundToInt(1f / Mathf.Max(smoothedFrame, 0.0001f))
            + "   lowest " + Mathf.RoundToInt(1f / Mathf.Max(shownWorstFrame, 0.0001f)));
        if (net.IsServer)
        {
            GUILayout.Label("Z: spawn one zombie");
            GUILayout.Label("X: waves " + (waves ? "(ON)" : "(off)"));
            GUILayout.Label("B: 30-zombie test " + (horde ? "(ON)" : "(off)"));
        }
        GUILayout.EndArea();

        if (net.IsServer && waves)
            GUI.Box(new Rect(Screen.width / 2f - 130, 55, 260, 26), onBreak
                ? "Clear! Next wave in " + Mathf.CeilToInt(Mathf.Max(0f, nextWaveAt - Time.time))
                : "Wave " + wave + "   " + (Zombie.Alive.Count + leftToSpawn) + " left");
    }
}

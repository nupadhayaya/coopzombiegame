using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

// Decides what comes and when. Test controls, host only: Z spawns one zombie, a new
// type each time. X starts waves with a break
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

    [Header("Who comes (chance out of 1, the rest are Shamblers)")]
    [SerializeField] float crawlers = 0.12f;
    [SerializeField] float runners = 0.22f;             // from wave 2
    [SerializeField] float moreRunnersPerWave = 0.05f;
    [SerializeField] float bloaters = 0.1f;             // from wave 3
    [SerializeField] float howlers = 0.1f;              // from wave 3
    [SerializeField] int mostBloaters = 2;              // alive at once
    [SerializeField] int mostHowlers = 1;

    bool horde;
    bool waves;
    bool onBreak;
    int wave;
    int leftToSpawn;
    ZombieType nextTest;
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

        if (Input.GetKeyDown(KeyCode.Z) && Spawn(nextTest)) nextTest = (ZombieType)(((int)nextTest + 1) % System.Enum.GetValues(typeof(ZombieType)).Length);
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

    public bool SpawnOne() => Spawn(Pick(horde ? 5 : wave));

    // New types show up as the waves go on.
    ZombieType Pick(int number)
    {
        float dice = Random.value;
        if ((dice -= crawlers) < 0f) return ZombieType.Crawler;
        if (number >= 2 && (dice -= runners + moreRunnersPerWave * Mathf.Min(number - 2, 5)) < 0f) return ZombieType.Runner;
        if (number >= 3 && (dice -= bloaters) < 0f) return CountAlive(ZombieType.Bloater) < mostBloaters ? ZombieType.Bloater : ZombieType.Shambler;
        if (number >= 3 && (dice -= howlers) < 0f) return CountAlive(ZombieType.Howler) < mostHowlers ? ZombieType.Howler : ZombieType.Shambler;
        return ZombieType.Shambler;
    }

    static int CountAlive(ZombieType type)
    {
        int count = 0;
        foreach (Zombie zombie in Zombie.Alive) if (zombie.Type == type) count++;
        return count;
    }

    bool Spawn(ZombieType type)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            Vector3 point = SpawnSpot();
            if (!NavMesh.SamplePosition(point, out NavMeshHit hit, 3f, NavMesh.AllAreas)) continue;

            NetworkObject made = Instantiate(zombiePrefab, hit.position, Quaternion.LookRotation(FlatDirection(transform.position - hit.position)));
            made.GetComponent<Zombie>().Become(type);
            made.Spawn();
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

    int announced;
    float announcedAt = -10f;
    bool testing = true;

    void OnGUI()
    {
        NetworkManager net = NetworkManager.Singleton;
        if (JoinMenu.Paused || GasRun.GameOver || net == null || !net.IsListening) return;
        RetroUI.Begin();

        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.F3) testing = !testing;
        if (testing)
        {
            string counts = "Zombies " + Zombie.Alive.Count + "  Bodies " + ZombieBody.All.Count;
            string speed = "FPS " + Mathf.RoundToInt(1f / Mathf.Max(smoothedFrame, 0.0001f)) + "  lowest " + Mathf.RoundToInt(1f / Mathf.Max(shownWorstFrame, 0.0001f));
            RetroHud.Testing(net.IsServer
                ? new[] { counts, speed, "Z: spawn a " + nextTest, "X: waves " + (waves ? "ON" : "off"), "B: 30-zombie test " + (horde ? "ON" : "off"), "F3: hide this" }
                : new[] { counts, speed, "F3: hide this" });
        }

        if (!net.IsServer || !waves) return;
        if (!onBreak && wave != announced)
        {
            announced = wave;
            announcedAt = Time.time;
        }
        RetroHud.Wave(wave, Zombie.Alive.Count + leftToSpawn, onBreak ? Mathf.CeilToInt(Mathf.Max(0f, nextWaveAt - Time.time)) : -1, Time.time - announcedAt);
    }
}

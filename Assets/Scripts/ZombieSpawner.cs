using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

// Runs the waves in WavePlan, host only. They start by themselves: a countdown to get
// ready, the wave, and another countdown when it's dead. GasRun starts it with the job
// and tells everyone how it's going.
//
// Test keys, host only and only while the F3 panel is open: X skips the countdown (or
// stops the waves), Z spawns one zombie, a new type each time, B keeps 30 alive for speed tests.
public class ZombieSpawner : MonoBehaviour
{
    [SerializeField] NetworkObject zombiePrefab;
    [SerializeField] int hordeSize = 30;                // never more alive than this. The rest wait.
    [SerializeField] float spawnDistance = 16f;
    [SerializeField] float timeBetweenSpawns = 0.1f;
    [SerializeField] Transform[] spawnPoints;           // in the order of WavePlan.Side. Leave empty to use a circle around this object.
    [SerializeField] float waveSpawnGap = 0.8f;

    const float ComesEarly = 6f;        // seconds until the next group, once nobody is left
    const float GiveUpAfter = 30f;      // the last two might be stuck somewhere

    readonly List<WavePlan.Arrival> coming = new List<WavePlan.Arrival>();
    bool horde;
    bool waves;
    bool onBreak;
    int wave;
    float clock;                // seconds into the wave
    float fewSince;
    ZombieType nextTest;
    float nextWaveAt;
    float nextSpawnAt;
    float smoothedFrame = 1f / 60f;
    float worstFrame;
    float shownWorstFrame;
    float worstResetAt;
    bool? testing;

    // For GasRun, which shows it to everyone.
    public int Wave => waves ? wave : 0;                // the one you're fighting, or the next one during a countdown
    public bool OnBreak => onBreak;
    public float NextWaveIn => Mathf.Max(0f, nextWaveAt - Time.time);
    public int Left => Zombie.Alive.Count + coming.Count;

    // How many waves are completely dead since they started.
    public int WavesCleared => waves ? wave - 1 : 0;

    bool Testing
    {
        get => testing ?? CrewRoom.Instance == null;    // test scenes start with it open
        set => testing = value;
    }

    void Update()
    {
        TrackFrameRate();

        NetworkManager net = NetworkManager.Singleton;
        if (net == null || !net.IsListening || !net.IsServer || !CrewRoom.Playing)
        {
            StopAll();
            return;
        }

        if (Testing) TestKeys();
        if (waves && onBreak)
        {
            if (Time.time >= nextWaveAt) StartWave();
        }
        else if (coming.Count > 0) BringNext();
        else if (waves && IsOver()) Break();

        if (horde && Zombie.Alive.Count < hordeSize && Time.time >= nextSpawnAt)
        {
            nextSpawnAt = Time.time + timeBetweenSpawns;
            Spawn(RandomType(), RandomSide());
        }
    }

    void TestKeys()
    {
        if (Input.GetKeyDown(KeyCode.Z) && Spawn(nextTest, RandomSide())) nextTest = (ZombieType)(((int)nextTest + 1) % System.Enum.GetValues(typeof(ZombieType)).Length);
        if (Input.GetKeyDown(KeyCode.B))
        {
            bool on = !horde;
            StopAll();
            horde = on;
        }
        if (!Input.GetKeyDown(KeyCode.X)) return;
        if (!waves) StartShift();
        else if (onBreak) nextWaveAt = Mathf.Min(nextWaveAt, Time.time + 3f);
        else StopAll();
    }

    // The job has started. The first countdown begins.
    public void StartShift()
    {
        StopAll();
        waves = true;
        wave = 0;
        Break();
    }

    // The van's engine is loud. This takes the place of the waves.
    public void StartEngine()
    {
        StopAll();
        clock = 0f;
        coming.AddRange(WavePlan.For(WavePlan.Engine, Players));
    }

    public void StopAll()
    {
        horde = false;
        waves = false;
        onBreak = false;
        coming.Clear();
    }

    static int Players => Mathf.Max(1, PlayerHealth.All.Count);

    void Break()
    {
        wave++;
        onBreak = true;
        nextWaveAt = Time.time + WavePlan.Number(wave).prepare;
    }

    void StartWave()
    {
        onBreak = false;
        clock = 0f;
        fewSince = Time.time;
        coming.Clear();
        coming.AddRange(WavePlan.For(WavePlan.Number(wave), Players));
    }

    void BringNext()
    {
        clock += Time.deltaTime;
        fewSince = Time.time;
        WavePlan.Arrival next = coming[0];
        if (Zombie.Alive.Count == 0) clock = Mathf.Max(clock, next.at - ComesEarly);
        if (clock < next.at || Time.time < nextSpawnAt || Zombie.Alive.Count >= hordeSize) return;
        nextSpawnAt = Time.time + waveSpawnGap;
        coming.RemoveAt(0);
        Spawn(next.type, next.side);
    }

    bool IsOver()
    {
        if (Zombie.Alive.Count > 2) fewSince = Time.time;
        return Zombie.Alive.Count == 0 || Time.time - fewSince > GiveUpAfter;
    }

    static WavePlan.Side RandomSide() => (WavePlan.Side)Random.Range(0, 4);

    static ZombieType RandomType()
    {
        float dice = Random.value;
        return dice < 0.12f ? ZombieType.Crawler : dice < 0.4f ? ZombieType.Runner : dice < 0.48f ? ZombieType.Bloater : dice < 0.52f ? ZombieType.Howler : ZombieType.Shambler;
    }

    // ---- Where they come in ----

    public Vector3 PlaceOf(WavePlan.Side side)
    {
        if (spawnPoints != null && spawnPoints.Length > 0) return spawnPoints[(int)side % spawnPoints.Length].position;
        float x = side == WavePlan.Side.RoadWest || side == WavePlan.Side.BackWest ? -1f : 1f;
        float z = side == WavePlan.Side.RoadWest || side == WavePlan.Side.RoadEast ? -1f : 1f;
        return transform.position + new Vector3(x, 0f, z).normalized * spawnDistance;
    }

    bool Spawn(ZombieType type, WavePlan.Side side)
    {
        for (int attempt = 0; attempt < 10; attempt++)
        {
            Vector2 spread = Random.insideUnitCircle * 2f;
            if (!NavMesh.SamplePosition(PlaceOf(side) + new Vector3(spread.x, 0f, spread.y), out NavMeshHit hit, 3f, NavMesh.AllAreas)) continue;

            NetworkObject made = Instantiate(zombiePrefab, hit.position, Quaternion.LookRotation(FlatDirection(transform.position - hit.position)));
            made.GetComponent<Zombie>().Become(type);
            made.Spawn();
            return true;
        }
        Debug.LogWarning("No walkable spot found to spawn a zombie at " + side + ".");
        return false;
    }

    static Vector3 FlatDirection(Vector3 direction)
    {
        direction.y = 0f;
        return direction.sqrMagnitude > 0.01f ? direction : Vector3.forward;
    }

    // ---- The test panel ----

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
        if (JoinMenu.Paused || GasRun.GameOver || CrewRoom.Waiting || net == null || !net.IsListening) return;
        if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.F3) Testing = !Testing;
        if (!Testing) return;

        RetroUI.Begin();
        string counts = "Zombies " + Zombie.Alive.Count + "  Bodies " + ZombieBody.All.Count;
        string speed = "FPS " + Mathf.RoundToInt(1f / Mathf.Max(smoothedFrame, 0.0001f)) + "  lowest " + Mathf.RoundToInt(1f / Mathf.Max(shownWorstFrame, 0.0001f));
        RetroHud.Testing(net.IsServer
            ? new[] { counts, speed, !waves ? "X: start the waves" : onBreak ? "X: skip the countdown" : "X: stop the waves", "Z: spawn a " + nextTest, "B: 30-zombie test " + (horde ? "ON" : "off"), "F3: hide this" }
            : new[] { counts, speed, "F3: hide this" });
    }
}

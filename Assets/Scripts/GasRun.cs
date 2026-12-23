using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

// The way to win: find gas in the house and pour it into the van, survive enough
// waves, start the engine, hold out while it warms up, then get everyone back to
// the van. If everyone goes down first, you lose. Sits on the van.
[RequireComponent(typeof(NetworkObject))]
public class GasRun : NetworkBehaviour
{
    public enum Stage { FindGas, StartEngine, WarmingUp, GetIn, Escaped, Lost }

    public static GasRun Instance { get; private set; }

    // Won or lost. Everything waits for the host to start again.
    public static bool GameOver => Instance != null && Instance.IsSpawned && Instance.stage.Value >= Stage.Escaped;

    // True on your own machine while you pour or start the engine, so Gun won't fire.
    public static bool HandsBusy { get; private set; }

    [SerializeField] NetworkObject canPrefab;

    [Header("Gas")]
    [SerializeField] int cansNeeded = 3;
    [SerializeField] int cansInTheHouse = 5;
    [SerializeField] int cansUpstairs = 2;              // at least this many
    [SerializeField] float pourSeconds = 3f;
    [SerializeField] Vector3[] hidingPlaces;            // a room can have several. Only one is used.

    [Header("Planks lying around")]
    [SerializeField] NetworkObject plankPilePrefab;
    [SerializeField] int plankPiles = 4;                // each in a room without gas

    [Header("Getting away")]
    [SerializeField] int wavesFirst = 3;                // Dispatch won't let you leave before this. 0 turns it off.
    [SerializeField] float startSeconds = 2f;
    [SerializeField] float warmUpSeconds = 40f;
    [SerializeField] int engineNoiseZombies = 14;       // extra zombies the noise brings

    [Header("Losing")]
    [SerializeField] float lostAfter = 2.5f;            // seconds with nobody left standing

    [Header("The van")]
    [SerializeField] Vector3 vanSize = new Vector3(5.4f, 2.2f, 2.2f);
    [SerializeField] float useDistance = 2.2f;
    [SerializeField] float getInDistance = 4f;

    readonly NetworkVariable<Stage> stage = new NetworkVariable<Stage>();
    readonly NetworkVariable<int> gas = new NetworkVariable<int>();
    readonly NetworkVariable<double> engineReadyAt = new NetworkVariable<double>();
    readonly NetworkVariable<double> startedAt = new NetworkVariable<double>();
    readonly NetworkVariable<double> endedAt = new NetworkVariable<double>();
    readonly NetworkVariable<int> peopleAtVan = new NetworkVariable<int>();
    readonly NetworkVariable<int> wavesDone = new NetworkVariable<int>();

    ZombieSpawner spawner;
    float progress;         // of what you're holding F for
    bool letGo = true;
    bool begun;
    double teamDownSince = -1;

    double Now => NetworkManager.ServerTime.Time;

    public override void OnNetworkSpawn()
    {
        Instance = this;
        if (!IsServer) return;
        spawner = FindAnyObjectByType<ZombieSpawner>();
        begun = false;
    }

    public override void OnNetworkDespawn()
    {
        if (Instance == this) Instance = null;
        HandsBusy = false;
    }

    // Host only.
    void Begin()
    {
        stage.Value = Stage.FindGas;
        gas.Value = 0;
        wavesDone.Value = 0;
        teamDownSince = -1;
        startedAt.Value = Now;
        HideThings();
    }

    void HideThings()
    {
        if (hidingPlaces == null || hidingPlaces.Length == 0) return;

        // Shuffle the rooms, then take a few from upstairs before the rest. A room
        // with many hiding places is no more likely to get something.
        RoomNames names = FindAnyObjectByType<RoomNames>();
        List<Vector3[]> rooms = hidingPlaces
            .GroupBy(p => names != null && names.At(p).Length > 0 ? names.At(p) + (p.y > 2f) : p.ToString())
            .Select(room => room.ToArray()).OrderBy(room => Random.value).ToList();
        List<Vector3[]> withGas = rooms.Where(room => room[0].y > 2f).Take(cansUpstairs).ToList();
        withGas.AddRange(rooms.Except(withGas).Take(Mathf.Max(0, cansInTheHouse - withGas.Count)).ToList());
        foreach (Vector3[] room in withGas) SpawnCan(AnyOf(room));

        if (plankPilePrefab == null) return;
        foreach (Vector3[] room in rooms.Except(withGas).Take(plankPiles)) SpawnPlanks(room);
    }

    // Turns the pile until it fits, so planks don't stick out of a wall.
    void SpawnPlanks(Vector3[] room)
    {
        Vector3 spot = AnyOf(room);
        Quaternion turn = Quaternion.identity;
        for (int attempt = 0; attempt < 80; attempt++)
        {
            spot = AnyOf(room);
            turn = Quaternion.Euler(0f, Random.Range(0f, 180f), 0f);
            if (!Physics.CheckBox(spot + Vector3.up * 0.14f, new Vector3(0.55f, 0.06f, 0.16f), turn,
                    GameLayers.World, QueryTriggerInteraction.Ignore)) break;
        }
        NetworkManager.SpawnManager.InstantiateAndSpawn(plankPilePrefab, position: spot, rotation: turn);
    }

    static Vector3 AnyOf(Vector3[] places) => places[Random.Range(0, places.Length)];

    // Host only. The shop uses this too.
    public void SpawnCan(Vector3 floor)
    {
        if (!IsServer) return;
        NetworkManager.SpawnManager.InstantiateAndSpawn(canPrefab,
            position: floor + Vector3.up * 0.4f, rotation: Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
    }

    bool JobDone => wavesDone.Value >= wavesFirst;

    public bool StillNeedsGas => stage.Value == Stage.FindGas;

    void Update()
    {
        if (!IsSpawned) return;
        if (IsServer) RunHost();
        UseVan();
    }

    void RunHost()
    {
        if (!begun)
        {
            begun = true;
            Begin();
        }

        // Only goes up, so turning waves off and on doesn't lose your progress.
        if (spawner != null && spawner.WavesCleared > wavesDone.Value) wavesDone.Value = spawner.WavesCleared;

        if (stage.Value == Stage.WarmingUp && Now >= engineReadyAt.Value) stage.Value = Stage.GetIn;

        if (stage.Value == Stage.GetIn)
        {
            int near = 0, everyone = 0;
            foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;
                if (client.PlayerObject.GetComponent<PlayerHealth>().IsDead) continue;  // no waiting for the dead
                everyone++;
                if (DistanceToVan(client.PlayerObject.transform.position) <= getInDistance) near++;
            }
            if (peopleAtVan.Value != near) peopleAtVan.Value = near;
            if (everyone > 0 && near == everyone) Escape();
        }

        if (!GameOver)
        {
            if (!PlayerHealth.TeamIsDown()) teamDownSince = -1;
            else if (teamDownSince < 0) teamDownSince = Now;
            else if (Now >= teamDownSince + lostAfter) Lose();
        }

        if (GameOver && !JoinMenu.Paused && Input.GetKeyDown(KeyCode.Return)) PlayAgain();
    }

    // The zombies stay and wander around you.
    void Lose()
    {
        stage.Value = Stage.Lost;
        endedAt.Value = Now;
        if (spawner != null) spawner.StopAll();
    }

    void Escape()
    {
        stage.Value = Stage.Escaped;
        endedAt.Value = Now;
        if (spawner != null) spawner.StopAll();
        ClearZombies();
    }

    static void ClearZombies()
    {
        foreach (Zombie zombie in Zombie.Alive.ToArray()) zombie.NetworkObject.Despawn();
    }

    // Puts everything back without anyone having to rejoin.
    void PlayAgain()
    {
        if (spawner != null) spawner.StopAll();
        ClearZombies();
        foreach (GasCan can in GasCan.All.ToArray()) if (can != null) can.NetworkObject.Despawn();
        foreach (PlankPile pile in PlankPile.All.ToArray()) if (pile != null) pile.NetworkObject.Despawn();
        foreach (ZombieBody body in ZombieBody.All.ToArray()) if (body != null) body.NetworkObject.Despawn();
        foreach (Barricade barricade in Barricade.All) barricade.StartOver();
        if (TeamCash.Instance != null) TeamCash.Instance.StartOver();

        foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null) continue;
            client.PlayerObject.GetComponent<PlayerHealth>().StartOver();
            client.PlayerObject.GetComponent<Gun>().StartOverRpc();
            if (client.PlayerObject.TryGetComponent(out PlankBag bag)) bag.StartOver();
        }
        Begin();
    }

    // Everyone runs this for their own player. Hold F at the van.
    void UseVan()
    {
        NetworkObject player = LocalPlayer();
        PlayerMove move = player != null ? player.GetComponent<PlayerMove>() : null;
        if (!Input.GetKey(KeyCode.F)) letGo = true;

        bool ready = move != null && IsUp(player) && !ReviveHands.Busy && letGo && Input.GetKey(KeyCode.F) && move.Velocity.magnitude < 1.5f
            && DistanceToVan(player.transform.position) <= useDistance
            && (stage.Value == Stage.FindGas && HeldCan(move) != null
                || stage.Value == Stage.StartEngine && JobDone && !move.IsCarrying);

        HandsBusy = ready;
        if (!ready)
        {
            progress = 0f;
            return;
        }

        progress += Time.deltaTime / (stage.Value == Stage.FindGas ? pourSeconds : startSeconds);
        if (progress < 1f) return;

        progress = 0f;
        letGo = false;
        if (stage.Value == Stage.FindGas) PourRpc(HeldCan(move).NetworkObject);
        else StartEngineRpc();
    }

    static GasCan HeldCan(PlayerMove move)
    {
        return move.Carried != null && move.Carried.TryGetComponent(out GasCan can) ? can : null;
    }

    [Rpc(SendTo.Server)]
    void PourRpc(NetworkObjectReference target, RpcParams rpcParams = default)
    {
        if (stage.Value != Stage.FindGas || !SenderIsHere(rpcParams)) return;
        if (!target.TryGet(out NetworkObject can) || !can.TryGetComponent(out GasCan _)) return;
        if (DistanceToVan(can.transform.position) > useDistance + 2f) return;

        can.Despawn();
        gas.Value++;
        if (gas.Value >= cansNeeded) stage.Value = Stage.StartEngine;
    }

    [Rpc(SendTo.Server)]
    void StartEngineRpc(RpcParams rpcParams = default)
    {
        if (stage.Value != Stage.StartEngine || !JobDone || !SenderIsHere(rpcParams)) return;
        stage.Value = Stage.WarmingUp;
        engineReadyAt.Value = Now + warmUpSeconds;
        if (spawner != null) spawner.Rush(engineNoiseZombies);
    }

    bool SenderIsHere(RpcParams rpcParams)
    {
        return NetworkManager.ConnectedClients.TryGetValue(rpcParams.Receive.SenderClientId, out NetworkClient client)
            && client.PlayerObject != null && IsUp(client.PlayerObject)
            && DistanceToVan(client.PlayerObject.transform.position) <= useDistance + 1.5f;
    }

    static bool IsUp(NetworkObject player) => player.GetComponent<PlayerHealth>().IsUp;

    // From the side of the van, not its middle.
    float DistanceToVan(Vector3 position)
    {
        Vector3 local = position - transform.position;
        float x = Mathf.Max(0f, Mathf.Abs(local.x) - vanSize.x * 0.5f);
        float z = Mathf.Max(0f, Mathf.Abs(local.z) - vanSize.z * 0.5f);
        return Mathf.Sqrt(x * x + z * z);
    }

    NetworkObject LocalPlayer()
    {
        return NetworkManager != null && NetworkManager.LocalClient != null ? NetworkManager.LocalClient.PlayerObject : null;
    }

    void OnGUI()
    {
        if (JoinMenu.Paused || !IsSpawned) return;
        NetworkObject player = LocalPlayer();
        if (player == null) return;

        if (GameOver)
        {
            ShowEnding();
            return;
        }

        GUI.Box(new Rect(Screen.width / 2f - 170, 86, 340, 26), Goal());

        PlayerMove move = player.GetComponent<PlayerMove>();
        bool holdingCan = HeldCan(move) != null;
        if (holdingCan || stage.Value != Stage.FindGas) PointAtVan(move);
        if (!IsUp(player) || DistanceToVan(player.transform.position) > useDistance) return;

        string hint = stage.Value == Stage.FindGas ? holdingCan ? "Hold F to pour the gas in" : "The van needs gas. Search the house."
            : stage.Value == Stage.StartEngine ? !JobDone ? "Dispatch: finish the job first." : move.IsCarrying ? "Put that down to start the engine" : "Hold F to start the engine. It will be loud."
            : "";
        if (hint.Length == 0) return;

        Rect box = new Rect(Screen.width / 2f - 150, Screen.height * 0.6f, 300, 28);
        GUI.Box(box, hint);
        if (progress <= 0f) return;
        GUI.color = Color.yellow;
        GUI.DrawTexture(new Rect(box.x, box.yMax + 4, box.width * progress, 6), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    string Goal()
    {
        switch (stage.Value)
        {
            case Stage.FindGas: return "Gas in the van " + gas.Value + " / " + cansNeeded + Waves();
            case Stage.StartEngine: return JobDone ? "The van is full. Start the engine." : "The van is full" + Waves();
            case Stage.WarmingUp: return "Hold out! Engine ready in " + Mathf.CeilToInt(Mathf.Max(0f, (float)(engineReadyAt.Value - Now)));
            default: return "Get to the van!   " + peopleAtVan.Value + " / " + (PlayerHealth.All.Count - PlayerHealth.DeadCount());
        }
    }

    string Waves()
    {
        return wavesFirst > 0 ? "      Waves survived " + Mathf.Min(wavesDone.Value, wavesFirst) + " / " + wavesFirst : "";
    }

    // A small label over the van, so you can find your way back.
    void PointAtVan(PlayerMove move)
    {
        Vector3 spot = move.View.WorldToScreenPoint(transform.position + Vector3.up * 2f);
        if (spot.z <= 0f) return;
        string text = "VAN " + Mathf.RoundToInt(Vector3.Distance(move.transform.position, transform.position)) + " m";
        GUI.Box(new Rect(Mathf.Clamp(spot.x - 40, 0, Screen.width - 80), Mathf.Clamp(Screen.height - spot.y - 12, 0, Screen.height - 24), 80, 24), text);
    }

    void ShowEnding()
    {
        int seconds = Mathf.RoundToInt((float)(endedAt.Value - startedAt.Value));
        bool lost = stage.Value == Stage.Lost;
        int dead = PlayerHealth.DeadCount();
        string text = (lost ? "NOBODY LEFT STANDING\nThe tow truck is on its way." : dead > 0 ? "YOU GOT OUT\nLeft behind: " + dead : "YOU GOT OUT")
            + "\n\nTime " + seconds / 60 + ":" + (seconds % 60).ToString("00")
            + (lost ? "\nGas in the van " + gas.Value + " / " + cansNeeded + "\nWaves survived " + wavesDone.Value : "")
            + (TeamCash.Instance != null ? "\nCash left $" + TeamCash.Instance.Amount : "")
            + (IsServer ? "\n\nPress Enter to play again" : "\n\nWaiting for the host to play again");
        GUI.Box(new Rect(Screen.width / 2f - 150, Screen.height / 2f - 95, 300, 190), text);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null;
        HandsBusy = false;
    }
}

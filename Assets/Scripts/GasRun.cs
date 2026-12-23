using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

// The way to win: find gas in the house and pour it into the van, survive enough
// waves, start the engine, hold out while it warms up, then get everyone back to
// the van. Sits on the van.
[RequireComponent(typeof(NetworkObject))]
public class GasRun : NetworkBehaviour
{
    public enum Stage { FindGas, StartEngine, WarmingUp, GetIn, Escaped }

    public static GasRun Instance { get; private set; }

    // True on your own machine while you pour or start the engine, so Gun won't fire.
    public static bool HandsBusy { get; private set; }

    [SerializeField] NetworkObject canPrefab;

    [Header("Gas")]
    [SerializeField] int cansNeeded = 3;
    [SerializeField] int cansInTheHouse = 5;
    [SerializeField] int cansUpstairs = 2;              // at least this many
    [SerializeField] float pourSeconds = 3f;
    [SerializeField] Vector3[] hidingPlaces;

    [Header("Getting away")]
    [SerializeField] int wavesFirst = 3;                // Dispatch won't let you leave before this. 0 turns it off.
    [SerializeField] float startSeconds = 2f;
    [SerializeField] float warmUpSeconds = 40f;
    [SerializeField] int engineNoiseZombies = 14;       // extra zombies the noise brings

    [Header("The van")]
    [SerializeField] Vector3 vanSize = new Vector3(5.4f, 2.2f, 2.2f);
    [SerializeField] float useDistance = 2.2f;
    [SerializeField] float getInDistance = 4f;

    readonly NetworkVariable<Stage> stage = new NetworkVariable<Stage>();
    readonly NetworkVariable<int> gas = new NetworkVariable<int>();
    readonly NetworkVariable<double> engineReadyAt = new NetworkVariable<double>();
    readonly NetworkVariable<double> startedAt = new NetworkVariable<double>();
    readonly NetworkVariable<double> escapedAt = new NetworkVariable<double>();
    readonly NetworkVariable<int> peopleAtVan = new NetworkVariable<int>();
    readonly NetworkVariable<int> wavesDone = new NetworkVariable<int>();

    ZombieSpawner spawner;
    float progress;         // of what you're holding F for
    bool letGo = true;
    bool begun;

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
        startedAt.Value = Now;
        HideCans();
    }

    void HideCans()
    {
        if (hidingPlaces == null || hidingPlaces.Length == 0) return;

        // Shuffle, then take a few from upstairs before the rest.
        List<Vector3> places = hidingPlaces.OrderBy(p => Random.value).ToList();
        List<Vector3> chosen = places.Where(p => p.y > 2f).Take(cansUpstairs).ToList();
        chosen.AddRange(places.Where(p => !chosen.Contains(p)).Take(Mathf.Max(0, cansInTheHouse - chosen.Count)));
        foreach (Vector3 place in chosen) SpawnCan(place);
    }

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
                everyone++;
                if (DistanceToVan(client.PlayerObject.transform.position) <= getInDistance) near++;
            }
            if (peopleAtVan.Value != near) peopleAtVan.Value = near;
            if (everyone > 0 && near == everyone) Escape();
        }

        if (stage.Value == Stage.Escaped && Input.GetKeyDown(KeyCode.Return)) PlayAgain();
    }

    void Escape()
    {
        stage.Value = Stage.Escaped;
        escapedAt.Value = Now;
        if (spawner != null) spawner.StopAll();
        foreach (Zombie zombie in Zombie.Alive.ToArray()) zombie.NetworkObject.Despawn();
    }

    // Puts everything back without anyone having to rejoin.
    void PlayAgain()
    {
        foreach (GasCan can in GasCan.All.ToArray()) if (can != null) can.NetworkObject.Despawn();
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

        bool ready = move != null && letGo && Input.GetKey(KeyCode.F) && move.Velocity.magnitude < 1.5f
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
            && client.PlayerObject != null
            && DistanceToVan(client.PlayerObject.transform.position) <= useDistance + 1.5f;
    }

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
        return NetworkManager.LocalClient != null ? NetworkManager.LocalClient.PlayerObject : null;
    }

    void OnGUI()
    {
        if (!IsSpawned) return;
        NetworkObject player = LocalPlayer();
        if (player == null) return;

        if (stage.Value == Stage.Escaped)
        {
            ShowEnding();
            return;
        }

        GUI.Box(new Rect(Screen.width / 2f - 170, 86, 340, 26), Goal());

        PlayerMove move = player.GetComponent<PlayerMove>();
        bool holdingCan = HeldCan(move) != null;
        if (holdingCan || stage.Value != Stage.FindGas) PointAtVan(move);
        if (DistanceToVan(player.transform.position) > useDistance) return;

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
            default: return "Get to the van!   " + peopleAtVan.Value + " / " + NetworkManager.ConnectedClientsIds.Count;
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
        int seconds = Mathf.RoundToInt((float)(escapedAt.Value - startedAt.Value));
        string text = "YOU GOT OUT\n\nTime " + seconds / 60 + ":" + (seconds % 60).ToString("00")
            + (TeamCash.Instance != null ? "\nCash left $" + TeamCash.Instance.Amount : "")
            + (IsServer ? "\n\nPress Enter to play again" : "\n\nWaiting for the host to play again");
        GUI.Box(new Rect(Screen.width / 2f - 150, Screen.height / 2f - 80, 300, 160), text);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null;
        HandsBusy = false;
    }
}

using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// The room you wait in before a job: four slots, a character each, and the settings.
// Nobody has a body in the game yet. When the host starts, everyone gets one, and when
// the job is over they come back here. The host keeps the list and settles arguments.
public class CrewRoom : NetworkBehaviour
{
    public const int Slots = 4;

    public struct Member : INetworkSerializable, IEquatable<Member>
    {
        public ulong Client;
        public FixedString32Bytes Name;
        public int Character;
        public bool Ready;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Client);
            serializer.SerializeValue(ref Name);
            serializer.SerializeValue(ref Character);
            serializer.SerializeValue(ref Ready);
        }

        public bool Equals(Member other) => Client == other.Client && Name.Equals(other.Name) && Character == other.Character && Ready == other.Ready;
    }

    public static CrewRoom Instance { get; private set; }

    // Zombies, gas and waves only run while this is true. Test scenes have no crew room.
    public static bool Playing => Instance == null || Instance.IsSpawned && Instance.playing.Value;

    // True on your own machine while you're in the room.
    public static bool Waiting => Instance != null && Instance.IsSpawned && Instance.MyBody == null;

    // The opening in the van, before the first job. VanRide shows it.
    public static bool Riding => Waiting && Instance.rideStart.Value > 0;

    // After the ride there's a moment before your body arrives. Don't flash the room.
    public static bool ShowsRoom => Waiting && !Riding && Time.unscaledTime > Instance.hiddenUntil;

    // The name on your own machine. Empty means "Player 2" and so on.
    public static string MyName
    {
        get => PlayerPrefs.GetString("Name", "");
        set => PlayerPrefs.SetString("Name", value);
    }

    public const int LongestName = 12;

    NetworkList<Member> crew;
    readonly NetworkVariable<int> rules = new NetworkVariable<int>();
    readonly NetworkVariable<bool> playing = new NetworkVariable<bool>();

    readonly NetworkVariable<double> rideStart = new NetworkVariable<double>();
    readonly NetworkVariable<int> rideCast = new NetworkVariable<int>();

    bool hadRide;                   // host only. Once per session is enough.
    float hiddenUntil;
    int scriptFor = -1;
    double timedRide;
    VanTalk.Script rideScript;
    float copiedAt = -10f;

    public int Rules => IsSpawned ? rules.Value : JobRules.Normal;
    public int Count => IsSpawned ? crew.Count : 0;
    public Member At(int slot) => crew[slot];

    NetworkObject MyBody => BodyOf(NetworkManager.LocalClient);
    static NetworkObject BodyOf(NetworkClient client) => client != null ? client.PlayerObject : null;

    void Awake()
    {
        Instance = this;
        crew = new NetworkList<Member>();
        if (!TryGetComponent(out VanRide _)) gameObject.AddComponent<VanRide>();
    }

    public override void OnDestroy()
    {
        if (Instance == this) Instance = null;
        base.OnDestroy();
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer)
        {
            HelloRpc(Short(MyName), CrewAnimator.Chosen);
            return;
        }

        rules.Value = JobRules.Saved;
        playing.Value = false;
        rideStart.Value = 0;
        hadRide = false;
        NetworkManager.OnClientDisconnectCallback += OnLeft;
        TakeSlot(NetworkManager.LocalClientId, MyName, CrewAnimator.Chosen);
    }

    public override void OnNetworkDespawn()
    {
        if (NetworkManager != null) NetworkManager.OnClientDisconnectCallback -= OnLeft;
    }

    // ---- Who's here (host only) ----

    // JoinMenu hands this to Netcode. It runs on the host for each person who tries to join.
    public void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        response.CreatePlayerObject = false;        // bodies come later, when the job starts
        response.Approved = true;
        if (request.ClientNetworkId == NetworkManager.ServerClientId) return;

        if (Count >= Slots) response.Reason = "That crew is full.";
        response.Approved = string.IsNullOrEmpty(response.Reason);
    }

    [Rpc(SendTo.Server)]
    void HelloRpc(FixedString32Bytes theirName, int wanted, RpcParams rpcParams = default)
    {
        TakeSlot(rpcParams.Receive.SenderClientId, theirName.ToString(), wanted);
    }

    void TakeSlot(ulong client, string theirName, int wanted)
    {
        if (SlotOf(client) >= 0) return;
        if (crew.Count >= Slots)
        {
            NetworkManager.DisconnectClient(client, "That crew is full.");
            return;
        }

        theirName = theirName.Trim();
        if (theirName.Length > LongestName) theirName = theirName.Substring(0, LongestName);
        if (theirName.Length == 0) theirName = "Player " + (crew.Count + 1);
        string plain = theirName.Length > LongestName - 2 ? theirName.Substring(0, LongestName - 2) : theirName;
        for (int i = 2; NameTaken(theirName); i++) theirName = plain + " " + i;     // test windows all share one name
        crew.Add(new Member { Client = client, Name = Short(theirName), Character = FreeCharacter(wanted, 1, client) });
    }

    bool NameTaken(string wanted)
    {
        foreach (Member member in crew) if (member.Name.ToString() == wanted) return true;
        return false;
    }

    // Cuts off what doesn't fit, which matters for letters that take more space.
    static FixedString32Bytes Short(string text)
    {
        var fits = new FixedString32Bytes();
        fits.CopyFromTruncated(text);
        return fits;
    }

    void OnLeft(ulong client)
    {
        int slot = SlotOf(client);
        if (slot >= 0) crew.RemoveAt(slot);
    }

    public int SlotOf(ulong client)
    {
        for (int i = 0; i < Count; i++)
            if (crew[i].Client == client) return i;
        return -1;
    }

    // No two people are the same character. This skips the ones that are taken.
    int FreeCharacter(int wanted, int step, ulong client)
    {
        int most = CrewAnimator.Names.Length;
        for (int i = 0; i < most; i++)
        {
            int option = ((wanted + i * step) % most + most) % most;
            bool taken = false;
            foreach (Member other in crew) taken |= other.Client != client && other.Character == option;
            if (!taken) return option;
        }
        return 0;
    }

    // -1 if they aren't in the room.
    public int CharacterOf(ulong client)
    {
        int slot = SlotOf(client);
        return slot < 0 ? -1 : crew[slot].Character;
    }

    // ---- What people press ----

    [Rpc(SendTo.Server)]
    void PickRpc(int step, RpcParams rpcParams = default)
    {
        ulong client = rpcParams.Receive.SenderClientId;
        int slot = SlotOf(client);
        if (slot < 0 || HasBody(client)) return;
        step = step < 0 ? -1 : 1;
        Member member = crew[slot];
        member.Character = FreeCharacter(member.Character + step, step, client);
        crew[slot] = member;
    }

    [Rpc(SendTo.Server)]
    void ReadyRpc(bool ready, RpcParams rpcParams = default)
    {
        int slot = SlotOf(rpcParams.Receive.SenderClientId);
        if (slot < 0) return;
        Member member = crew[slot];
        member.Ready = ready;
        crew[slot] = member;
    }

    // For people who come in while the others are already working.
    [Rpc(SendTo.Server)]
    void WalkInRpc(RpcParams rpcParams = default)
    {
        ulong client = rpcParams.Receive.SenderClientId;
        if (playing.Value && !GasRun.GameOver && SlotOf(client) >= 0 && !HasBody(client)) GiveBody(client);
    }

    void ChangeRule(int which, int step)
    {
        if (!IsServer || playing.Value || rideStart.Value > 0) return;
        int options = JobRules.All[which].options.Length;
        rules.Value = JobRules.With(rules.Value, which, (JobRules.Choice(rules.Value, which) + step + options) % options);
        JobRules.Saved = rules.Value;
    }

    // The host doesn't need to be ready. Pressing start says enough.
    int NotReady()
    {
        int count = 0;
        foreach (Member member in crew)
            if (!member.Ready && member.Client != NetworkManager.ServerClientId) count++;
        return count;
    }

    // ---- Starting and coming back (host only) ----

    void StartJob()
    {
        if (!IsServer || playing.Value || rideStart.Value > 0 || NotReady() > 0) return;
        if (hadRide)
        {
            Arrive();
            return;
        }
        hadRide = true;
        NobodyReady();              // from here, ready means "skip this"
        rideCast.Value = PackCast();
        rideStart.Value = NetworkManager.ServerTime.Time + 0.2;
    }

    void Arrive()
    {
        rideStart.Value = 0;
        playing.Value = true;
        foreach (Member member in crew) GiveBody(member.Client);
    }

    void NobodyReady()
    {
        for (int i = 0; i < crew.Count; i++)
        {
            Member member = crew[i];
            member.Ready = false;
            crew[i] = member;
        }
    }

    // ---- The ride ----

    public float RideTime { get; private set; }

    // The host's clock can hop when a window runs slowly. This one always runs on
    // smoothly, and drifts back in step.
    void KeepTime()
    {
        float host = (float)(NetworkManager.ServerTime.Time - rideStart.Value);
        float next = RideTime + Time.unscaledDeltaTime;
        if (timedRide != rideStart.Value || Mathf.Abs(host - next) > 1.5f) RideTime = host;
        else RideTime = Mathf.Max(RideTime, next + (host - next) * Mathf.Min(1f, Time.unscaledDeltaTime));
        timedRide = rideStart.Value;
    }

    // Who's in the van and a number to mix the lines with, all in one.
    int PackCast()
    {
        int packed = UnityEngine.Random.Range(0, 100000);
        for (int i = Slots - 1; i >= 0; i--) packed = packed * 8 + (i < crew.Count ? crew[i].Character + 1 : 0);
        return packed;
    }

    public int[] RideCast
    {
        get
        {
            var cast = new List<int>();
            for (int i = 0, packed = rideCast.Value; i < Slots; i++, packed /= 8)
                if (packed % 8 > 0) cast.Add(packed % 8 - 1);
            return cast.ToArray();
        }
    }

    public VanTalk.Script RideScript
    {
        get
        {
            if (rideScript == null || scriptFor != rideCast.Value)
            {
                scriptFor = rideCast.Value;
                rideScript = VanTalk.Write(RideCast, scriptFor);
            }
            return rideScript;
        }
    }

    public void VoteSkip() => ReadyRpc(true);

    public int SkipVotes
    {
        get
        {
            int count = 0;
            foreach (Member member in crew) if (member.Ready) count++;
            return count;
        }
    }

    bool HasBody(ulong client) => NetworkManager.ConnectedClients.TryGetValue(client, out NetworkClient found) && BodyOf(found) != null;

    void GiveBody(ulong client)
    {
        if (!NetworkManager.ConnectedClients.ContainsKey(client) || HasBody(client)) return;
        GameObject body = Instantiate(NetworkManager.NetworkConfig.PlayerPrefab, StartSpot(client), Quaternion.identity);
        body.GetComponent<NetworkObject>().SpawnAsPlayerObject(client);
    }

    // Next to the van, side by side, so nobody appears inside someone else.
    public Vector3 StartSpot(ulong client) => new Vector3(6.4f - Mathf.Max(0, SlotOf(client)) * 1.2f, 1.1f, -4.2f);

    // GasRun calls this after it has cleaned up the house.
    public void ComeBack()
    {
        if (!IsServer) return;
        playing.Value = false;
        foreach (NetworkClient client in new List<NetworkClient>(NetworkManager.ConnectedClientsList))
            if (BodyOf(client) != null) client.PlayerObject.Despawn();

        NobodyReady();
    }

    // ---- The screen. RetroLobby draws it ----

    void Update()
    {
        if (IsSpawned && rideStart.Value > 0) KeepTime();
        if (Riding) hiddenUntil = Time.unscaledTime + 1.5f;
        if (IsSpawned && IsServer && rideStart.Value > 0 && (RideTime >= RideScript.length || SkipVotes >= Count)) Arrive();
        if (!ShowsRoom) return;
        if (Input.GetKeyDown(KeyCode.LeftArrow)) Pick(-1);
        if (Input.GetKeyDown(KeyCode.RightArrow)) Pick(1);
    }

    void Pick(int step) => PickRpc(step);

    void OnGUI()
    {
        if (!ShowsRoom || JoinMenu.Leaving) return;
        RetroUI.Begin();

        int mine = SlotOf(NetworkManager.LocalClientId);
        var cards = new RetroLobby.Card[Slots];
        for (int i = 0; i < Count; i++)
        {
            Member member = crew[i];
            cards[i] = new RetroLobby.Card
            {
                taken = true, you = i == mine, host = member.Client == NetworkManager.ServerClientId, ready = member.Ready,
                name = member.Name.ToString(), character = member.Character
            };
        }

        var room = new RetroLobby.Room
        {
            cards = cards, code = JoinMenu.Code, rules = rules.Value, host = IsServer, running = playing.Value,
            waitingFor = NotReady(), justCopied = Time.unscaledTime - copiedAt < 1.5f
        };
        switch (RetroLobby.Draw(room, out int which, out int step))
        {
            case RetroLobby.Pick.Character: Pick(step); break;
            case RetroLobby.Pick.Rule: ChangeRule(which, step); break;
            case RetroLobby.Pick.Ready: if (mine >= 0) ReadyRpc(!crew[mine].Ready); break;
            case RetroLobby.Pick.Start: StartJob(); break;
            case RetroLobby.Pick.WalkIn: WalkInRpc(); break;
            case RetroLobby.Pick.SendHome: if (IsServer && which < crew.Count) NetworkManager.DisconnectClient(crew[which].Client, "The host sent you home."); break;
            case RetroLobby.Pick.Leave: JoinMenu.Leave(); break;
            case RetroLobby.Pick.Copy:
                GUIUtility.systemCopyBuffer = JoinMenu.Code;
                copiedAt = Time.unscaledTime;
                break;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetInstance() => Instance = null;
}

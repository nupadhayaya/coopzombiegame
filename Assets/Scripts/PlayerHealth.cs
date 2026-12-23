using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// The host owns every player's health. At zero you go down and can only crawl.
// Someone has to help you up before you bleed out. ReviveHands is the other half:
// it holds the F key and the text on screen.
public class PlayerHealth : NetworkBehaviour
{
    public enum Life { Up, Down, Dead }

    public const ulong NoOne = ulong.MaxValue;
    public static readonly List<PlayerHealth> All = new List<PlayerHealth>();

    [SerializeField] int maxHealth = 100;

    [Header("Being hurt (shares of full health)")]
    [SerializeField] float hurtBelow = 0.6f;            // you start to slow down here
    [SerializeField] float limpBelow = 0.35f;           // and start to limp here
    [SerializeField] float worstAt = 0.1f;              // everything is at its worst here
    [SerializeField] float hurtSpeed = 0.75f;           // share of normal speed at your worst

    [Header("Going down")]
    [SerializeField] float bleedSeconds = 30f;
    [SerializeField] float reviveSeconds = 4f;          // a teammate helping you up
    [SerializeField] float selfReviveSeconds = 5f;      // on your own, once per game
    [SerializeField] int reviveHealth = 40;
    [SerializeField] float safeSeconds = 2.5f;          // nothing hurts you right after you get up
    [SerializeField] float helpDistance = 2.2f;

    [Header("Looks")]
    [SerializeField] Transform model;                   // what falls over. Empty uses the capsule.
    [SerializeField] float lieDown = 0.5f;              // how far the middle of it drops

    readonly NetworkVariable<int> health = new NetworkVariable<int>();
    readonly NetworkVariable<Life> life = new NetworkVariable<Life>();
    readonly NetworkVariable<double> bleedOutAt = new NetworkVariable<double>();
    readonly NetworkVariable<ulong> helper = new NetworkVariable<ulong>(NoOne);
    readonly NetworkVariable<double> helpDoneAt = new NetworkVariable<double>();
    readonly NetworkVariable<bool> usedSecondChance = new NetworkVariable<bool>();

    double bleedLeft;       // host only, while someone is helping
    double safeUntil;       // host only

    public int Current => health.Value;
    public bool IsFull => health.Value >= maxHealth;
    public string Name => "Player " + (OwnerClientId + 1);

    public bool IsUp => life.Value == Life.Up;
    public bool IsDown => life.Value == Life.Down;
    public bool IsDead => life.Value == Life.Dead;
    public ulong Helper => helper.Value;
    public bool BeingHelped => IsDown && helper.Value != NoOne;
    public float HelpDistance => helpDistance;
    public float BleedLeft => Mathf.Max(0f, (float)(bleedOutAt.Value - Now));
    public float HelpProgress => BeingHelped ? Mathf.Clamp01(1f - (float)(helpDoneAt.Value - Now) / HelpSeconds) : 0f;

    // Playing alone, you can get yourself up once.
    public bool HasSecondChance => IsDown && All.Count == 1 && !usedSecondChance.Value;

    // 0 is fine, 1 is almost dead.
    public float Hurt => IsDead ? 0f : Mathf.InverseLerp(hurtBelow, worstAt, Share);
    public float Limp => IsUp ? Mathf.InverseLerp(limpBelow, worstAt, Share) : 0f;
    public float SpeedShare => Mathf.Lerp(1f, hurtSpeed, Hurt);

    float Share => health.Value / (float)maxHealth;
    float HelpSeconds => helper.Value == OwnerClientId ? selfReviveSeconds : reviveSeconds;
    double Now => NetworkManager.ServerTime.Time;

    PlayerMove move;
    DamageScreen screen;
    CameraFeel cameraFeel;
    float flash;

    void Awake()
    {
        move = GetComponent<PlayerMove>();
        if (model == null) model = MakeModel();
    }

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        if (IsServer) health.Value = maxHealth;
        life.OnValueChanged += OnLifeChanged;
        ShowLife();
        if (!IsOwner) return;

        cameraFeel = GetComponent<CameraFeel>();
        if (!TryGetComponent(out screen)) screen = gameObject.AddComponent<DamageScreen>();
        if (!TryGetComponent(out ReviveHands _)) gameObject.AddComponent<ReviveHands>();
        health.OnValueChanged += OnHealthChanged;
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        life.OnValueChanged -= OnLifeChanged;
        health.OnValueChanged -= OnHealthChanged;
    }

    // Only on your own screen.
    void OnHealthChanged(int before, int now)
    {
        int damage = before - now;
        if (damage <= 0) return;

        flash = 1f;
        screen.Hit(damage);
        if (cameraFeel != null) cameraFeel.Hit(damage);
    }

    // On every screen.
    void OnLifeChanged(Life before, Life now)
    {
        ShowLife();
        if (!IsOwner) return;
        if (now != Life.Up) move.DropCarried();
        if (now == Life.Dead) screen.Died();
    }

    // Flat on the ground, with the gun put away, unless you're up.
    void ShowLife()
    {
        if (model != null)
        {
            model.localPosition = IsUp ? Vector3.zero : Vector3.down * lieDown;
            model.localRotation = IsUp ? Quaternion.identity : Quaternion.Euler(90f, 0f, 0f);
        }
        foreach (MeshRenderer held in move.View.GetComponentsInChildren<MeshRenderer>(true)) held.enabled = IsUp;
    }

    // The capsule sits on the player itself, which has to stay upright. So this
    // moves it to a child that can fall over.
    Transform MakeModel()
    {
        if (!TryGetComponent(out MeshRenderer capsule) || !TryGetComponent(out MeshFilter shape)) return null;

        GameObject copy = new GameObject("Model") { layer = gameObject.layer };
        copy.transform.SetParent(transform, false);
        copy.AddComponent<MeshFilter>().sharedMesh = shape.sharedMesh;
        copy.AddComponent<MeshRenderer>().sharedMaterials = capsule.sharedMaterials;
        capsule.enabled = false;
        return copy.transform;
    }

    void Update()
    {
        flash = Mathf.MoveTowards(flash, 0f, 3f * Time.deltaTime);
        if (IsSpawned && IsServer) RunHost();
    }

    void RunHost()
    {
        if (IsUp || GasRun.GameOver) return;

        // GasRun ends the game. Test scenes without a van just start over.
        if (GasRun.Instance == null && TeamIsDown())
        {
            foreach (PlayerHealth player in All) player.StartOver();
            return;
        }
        if (!IsDown) return;

        if (helper.Value != NoOne)
        {
            if (!CanHelp(helper.Value)) StopHelping();
            else if (Now >= helpDoneAt.Value) GetUp();
        }
        else if (Now >= bleedOutAt.Value) life.Value = Life.Dead;
    }

    // True once nobody is left who could save the others.
    public static bool TeamIsDown()
    {
        foreach (PlayerHealth player in All)
            if (player.IsUp || player.HasSecondChance) return false;
        return All.Count > 0;
    }

    public static PlayerHealth FirstDead()
    {
        foreach (PlayerHealth player in All)
            if (player.IsDead) return player;
        return null;
    }

    public static int DeadCount()
    {
        int count = 0;
        foreach (PlayerHealth player in All)
            if (player.IsDead) count++;
        return count;
    }

    // Host only.
    public void TakeDamage(int amount)
    {
        if (!IsServer || !IsUp || Now < safeUntil) return;

        health.Value = Mathf.Max(0, health.Value - amount);
        if (health.Value > 0) return;

        helper.Value = NoOne;
        bleedOutAt.Value = Now + bleedSeconds;
        life.Value = Life.Down;
    }

    // The helper's machine sends this when they start and stop holding F.
    // The host does the counting.
    [Rpc(SendTo.Server)]
    public void HelpRpc(bool helping, RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;
        if (!helping)
        {
            if (helper.Value == sender) StopHelping();
            return;
        }

        if (!IsDown || GasRun.GameOver || helper.Value != NoOne || !CanHelp(sender)) return;
        helper.Value = sender;
        bleedLeft = bleedOutAt.Value - Now;     // the bleeding waits while you're helped
        helpDoneAt.Value = Now + HelpSeconds;
    }

    bool CanHelp(ulong clientId)
    {
        if (clientId == OwnerClientId) return HasSecondChance;
        foreach (PlayerHealth player in All)
            if (player.OwnerClientId == clientId)
                return player.IsUp && Vector3.Distance(player.transform.position, transform.position) <= helpDistance + 1f;
        return false;
    }

    void StopHelping()
    {
        if (!IsServer || helper.Value == NoOne) return;
        helper.Value = NoOne;
        bleedOutAt.Value = Now + bleedLeft;
    }

    void GetUp()
    {
        if (helper.Value == OwnerClientId) usedSecondChance.Value = true;
        StandUp(reviveHealth);
    }

    void StandUp(int withHealth)
    {
        helper.Value = NoOne;
        health.Value = withHealth;
        safeUntil = Now + safeSeconds;
        life.Value = Life.Up;
    }

    // Host only. The shop uses this for the dead.
    public void BringBack(Vector3 place)
    {
        if (!IsServer || !IsDead) return;
        StandUp(maxHealth);
        GoToRpc(place);
    }

    // Host only. Back to the start in one piece, for a new game.
    public void StartOver()
    {
        if (!IsServer) return;
        usedSecondChance.Value = false;
        StandUp(maxHealth);
        StartOverRpc();
    }

    [Rpc(SendTo.Owner)]
    void StartOverRpc()
    {
        move.GoToStart();
    }

    [Rpc(SendTo.Owner)]
    void GoToRpc(Vector3 place)
    {
        move.GoTo(place);
    }

    // Host only.
    public void Heal(int amount)
    {
        if (IsServer && IsUp) health.Value = Mathf.Min(maxHealth, health.Value + amount);
    }

    void OnGUI()
    {
        if (JoinMenu.Paused || !IsSpawned || !IsOwner) return;

        // The bar goes from green to red, and flashes white when you're hit.
        // While you're down it shows how long you have left.
        float share = IsDown && !BeingHelped ? BleedLeft / bleedSeconds : IsDown ? HelpProgress : Share;
        string text = IsDead ? "Dead" : !IsDown ? "Health " + health.Value : BeingHelped ? "Getting up" : "Down " + Mathf.CeilToInt(BleedLeft);
        Rect box = new Rect(20, Screen.height - 50, 140, 30);
        GUI.Box(box, GUIContent.none);
        Color fill = Color.Lerp(new Color(0.65f, 0.1f, 0.08f), new Color(0.3f, 0.5f, 0.25f), Mathf.InverseLerp(0.2f, 0.7f, Share));
        GUI.color = Color.Lerp(fill, Color.white, flash);
        GUI.DrawTexture(new Rect(box.x + 3, box.y + 3, (box.width - 6) * Mathf.Clamp01(share), box.height - 6), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(box.x + 10, box.y + 4, box.width, box.height), text);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetList() => All.Clear();
}

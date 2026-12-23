using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// An opening that players can nail planks over. Put it on an empty object in the
// middle of a doorway, at floor level, with the blue arrow (Z) pointing through
// it. The planks appear by themselves. The host decides everything.
[RequireComponent(typeof(NetworkObject))]
public class Barricade : NetworkBehaviour
{
    public static readonly List<Barricade> All = new List<Barricade>();

    [SerializeField] float width = 2f;                  // of the opening
    [SerializeField] bool window;                       // the opening starts at waist height
    [SerializeField] int plankHealth = 100;             // a zombie hits for 10 a second
    [SerializeField] Material plankMaterial;

    // The first plank is too high to vault. The gap at head height is for shooting.
    static readonly float[] DoorHeights = { 1.3f, 0.6f, 1.95f };
    static readonly float[] WindowHeights = { 1.35f, 1f, 1.9f };
    static readonly float[] Tilts = { 3f, -2f, -4f };
    const float ZombieReach = 0.9f;
    const float FloorHeight = 2f;                       // further up or down is another floor

    readonly NetworkVariable<int> planks = new NetworkVariable<int>();

    Transform[] boards;
    float[] Heights => window ? WindowHeights : DoorHeights;
    int health;             // of the newest plank. Host only.
    float shakeUntil;

    public int Planks => planks.Value;
    public bool IsFull => planks.Value >= Heights.Length;
    public int MaxPlanks => Heights.Length;

    void Awake()
    {
        boards = new Transform[Heights.Length];
        for (int i = 0; i < boards.Length; i++)
        {
            GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = "Plank";
            board.transform.SetParent(transform, false);
            board.transform.localPosition = new Vector3(0f, Heights[i], 0f);
            board.transform.localRotation = Quaternion.Euler(0f, 0f, Tilts[i]);
            board.transform.localScale = new Vector3(width + 0.4f, 0.22f, 0.08f);
            if (plankMaterial != null) board.GetComponent<Renderer>().sharedMaterial = plankMaterial;
            board.SetActive(false);
            boards[i] = board.transform;
        }
    }

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        planks.OnValueChanged += OnPlanksChanged;
        ShowPlanks();
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        planks.OnValueChanged -= OnPlanksChanged;
        foreach (Transform board in boards)
            if (board != null) board.gameObject.SetActive(false);
    }

    void OnPlanksChanged(int before, int now) => ShowPlanks();

    void ShowPlanks()
    {
        for (int i = 0; i < boards.Length; i++) boards[i].gameObject.SetActive(i < planks.Value);
    }

    void Update()
    {
        // Rattle for a moment after every hit.
        bool shaking = Time.time < shakeUntil;
        for (int i = 0; i < boards.Length; i++)
            boards[i].localPosition = new Vector3(0f, Heights[i], shaking ? Mathf.Sin(Time.time * 70f + i) * 0.03f : 0f);
    }

    // Host only.
    public bool AddPlank()
    {
        if (!IsServer || IsFull || !IsClear()) return false;
        planks.Value++;
        health = plankHealth;
        return true;
    }

    // Host only.
    public bool RemovePlank()
    {
        if (!IsServer || planks.Value <= 0) return false;
        planks.Value--;
        health = plankHealth;
        return true;
    }

    // Host only.
    public void StartOver()
    {
        if (IsServer) planks.Value = 0;
    }

    // Host only.
    public void TakeDamage(int amount)
    {
        if (!IsServer || planks.Value <= 0) return;

        health -= amount;
        if (health <= 0) RemovePlank();
        ShakeRpc();
    }

    [Rpc(SendTo.Everyone)]
    void ShakeRpc()
    {
        shakeUntil = Time.time + 0.2f;
    }

    // You can't board up a doorway while someone is standing in it.
    public bool IsClear()
    {
        foreach (PlankBag player in PlankBag.All)
            if (IsInOpening(player.transform.position)) return false;
        foreach (Zombie zombie in Zombie.Alive)
            if (IsInOpening(zombie.transform.position)) return false;
        return true;
    }

    bool IsInOpening(Vector3 position)
    {
        Vector3 local = transform.InverseTransformPoint(position);
        return Mathf.Abs(local.x) < width * 0.5f + 0.3f && Mathf.Abs(local.z) < 0.6f && OnThisFloor(local.y);
    }

    public float DistanceFrom(Vector3 position)
    {
        Vector3 offset = position - transform.position;
        if (!OnThisFloor(offset.y)) return float.MaxValue;
        offset.y = 0f;
        return offset.magnitude;
    }

    static bool OnThisFloor(float height) => height > -FloorHeight && height < FloorHeight;

    // Keeps a crowd from shoving the front zombie through the planks.
    public Vector3 PushBack(Vector3 zombie)
    {
        float side = transform.InverseTransformPoint(zombie).z;
        if (Mathf.Abs(side) > 0.5f) return Vector3.zero;
        return transform.forward * (side > 0f ? 1.5f : -1.5f);
    }

    // Finds the boarded opening that a zombie is standing at, with its victim on
    // the other side.
    public static Barricade Between(Vector3 zombie, Vector3 victim)
    {
        foreach (Barricade barricade in All)
        {
            if (barricade.planks.Value <= 0) continue;
            Vector3 from = barricade.transform.InverseTransformPoint(zombie);
            if (Mathf.Abs(from.x) > barricade.width * 0.5f + 0.3f || Mathf.Abs(from.z) > ZombieReach) continue;
            if (!OnThisFloor(from.y)) continue;
            Vector3 to = barricade.transform.InverseTransformPoint(victim);
            if (from.z > 0f != to.z > 0f) return barricade;
        }
        return null;
    }

    // True if a straight walk goes through boards.
    public static bool Blocks(Vector3 from, Vector3 to)
    {
        foreach (Barricade barricade in All)
        {
            if (barricade.planks.Value <= 0) continue;
            Vector3 a = barricade.transform.InverseTransformPoint(from);
            Vector3 b = barricade.transform.InverseTransformPoint(to);
            if (!OnThisFloor(a.y) || a.z > 0f == b.z > 0f) continue;
            float x = Mathf.Lerp(a.x, b.x, a.z / (a.z - b.z));
            if (Mathf.Abs(x) < barricade.width * 0.5f + 0.3f) return true;
        }
        return false;
    }

    // Shows the opening in the Scene view, so it's easy to line up.
    void OnDrawGizmos()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(1f, 0.6f, 0.2f);
        if (window) Gizmos.DrawWireCube(new Vector3(0f, 1.65f, 0f), new Vector3(width, 1.7f, 0.1f));
        else Gizmos.DrawWireCube(new Vector3(0f, 1.1f, 0f), new Vector3(width, 2.2f, 0.1f));
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetList() => All.Clear();
}

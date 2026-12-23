using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// Goes on the Player prefab. Counts the planks you carry and lets you nail them up.
// You start with none: find them around the house (E) or buy them.
// Hold F to nail, hold T to take one down. You have to stand still, and you can't
// shoot while you do it.
public class PlankBag : NetworkBehaviour
{
    public static readonly List<PlankBag> All = new List<PlankBag>();

    [SerializeField] int startingPlanks = 0;
    [SerializeField] int maxPlanks = 6;
    [SerializeField] float nailSeconds = 1.2f;
    [SerializeField] float useDistance = 2.2f;
    [SerializeField] float standStillSpeed = 1.5f;
    [SerializeField] float reach = 3f;                  // for picking planks up

    readonly NetworkVariable<int> count = new NetworkVariable<int>();

    PlayerMove move;
    PlayerHealth health;
    Barricade near;
    PlankPile pile;             // the planks you're looking at
    KeyCode heldKey = KeyCode.None;
    float progress;             // 0 to 1
    bool letGo = true;          // each plank needs a fresh press
    float hostReadyAt;

    public bool IsFull => count.Value >= maxPlanks;
    public bool Busy => heldKey != KeyCode.None;

    void Awake()
    {
        move = GetComponent<PlayerMove>();
        health = GetComponent<PlayerHealth>();
    }

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        if (IsServer) count.Value = startingPlanks;
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
    }

    // Host only.
    public void StartOver()
    {
        if (IsServer) count.Value = startingPlanks;
    }

    // Host only.
    public void Add(int amount)
    {
        if (IsServer) count.Value = Mathf.Min(maxPlanks, count.Value + amount);
    }

    void Update()
    {
        if (!IsSpawned || !IsOwner) return;

        pile = health.IsUp && !move.IsCarrying ? LookingAt() : null;
        if (pile != null && !IsFull && !JoinMenu.Paused && Input.GetKeyDown(KeyCode.E)) TakeRpc(pile.NetworkObject);

        near = Nearest();
        KeyCode key = Input.GetKey(KeyCode.F) ? KeyCode.F : Input.GetKey(KeyCode.T) ? KeyCode.T : KeyCode.None;
        if (key == KeyCode.None) letGo = true;

        if (!letGo || !CanWork(key))
        {
            heldKey = KeyCode.None;
            progress = 0f;
            return;
        }

        if (key != heldKey) progress = 0f;
        heldKey = key;
        progress += Time.deltaTime / nailSeconds;
        if (progress < 1f) return;

        if (key == KeyCode.F) NailRpc(near.NetworkObject);
        else TearDownRpc(near.NetworkObject);
        heldKey = KeyCode.None;
        progress = 0f;
        letGo = false;
    }

    bool CanWork(KeyCode key)
    {
        if (key == KeyCode.None || near == null || move.IsCarrying) return false;
        if (!health.IsUp || ReviveHands.Busy) return false;
        if (move.Velocity.magnitude > standStillSpeed) return false;
        return key == KeyCode.F
            ? count.Value > 0 && !near.IsFull && near.IsClear()
            : near.Planks > 0 && !IsFull;
    }

    PlankPile LookingAt()
    {
        Transform cam = move.View.transform;
        if (!Physics.SphereCast(cam.position, 0.25f, cam.forward, out RaycastHit hit, reach,
                1 << GameLayers.Body, QueryTriggerInteraction.Ignore)) return null;
        PlankPile found = hit.collider.GetComponentInParent<PlankPile>();
        if (found == null || !found.IsSpawned) return null;
        return Physics.Linecast(cam.position, hit.point, GameLayers.World, QueryTriggerInteraction.Ignore) ? null : found;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void TakeRpc(NetworkObjectReference target)
    {
        if (!health.IsUp || !target.TryGet(out NetworkObject found) || !found.TryGetComponent(out PlankPile planks)) return;
        if (Vector3.Distance(found.transform.position, transform.position) > reach + 1.5f) return;
        Add(planks.Take(maxPlanks - count.Value));
    }

    Barricade Nearest()
    {
        Barricade nearest = null;
        float best = useDistance;
        foreach (Barricade barricade in Barricade.All)
        {
            float distance = barricade.DistanceFrom(transform.position);
            if (distance > best) continue;
            best = distance;
            nearest = barricade;
        }
        return nearest;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void NailRpc(NetworkObjectReference target)
    {
        if (count.Value <= 0 || !HostAllows(target, out Barricade barricade)) return;
        if (barricade.AddPlank()) count.Value--;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void TearDownRpc(NetworkObjectReference target)
    {
        if (IsFull || !HostAllows(target, out Barricade barricade)) return;
        if (barricade.RemovePlank()) count.Value++;
    }

    bool HostAllows(NetworkObjectReference target, out Barricade barricade)
    {
        barricade = null;
        if (Time.time < hostReadyAt || !health.IsUp) return false;
        if (!target.TryGet(out NetworkObject networkObject)) return false;
        if (!networkObject.TryGetComponent(out barricade)) return false;
        if (barricade.DistanceFrom(transform.position) > useDistance + 1f) return false;

        // Some slack, because lag can bunch messages together.
        hostReadyAt = Time.time + nailSeconds * 0.5f;
        return true;
    }

    void OnGUI()
    {
        if (JoinMenu.Paused || !IsSpawned || !IsOwner) return;
        GUI.Box(new Rect(20, Screen.height - 104, 140, 30), "Planks " + count.Value + " / " + maxPlanks);
        if (pile != null)
            GUI.Box(new Rect(Screen.width / 2f - 100, Screen.height * 0.5f + 24f, 200, 26),
                IsFull ? "You can't carry more planks" : "E: take " + Mathf.Min(pile.Left, maxPlanks - count.Value) + (pile.Left == 1 ? " plank" : " planks"));
        if (near == null || !health.IsUp) return;

        string text = "Boards " + near.Planks + " / " + near.MaxPlanks;
        if (move.IsCarrying) text += "\nPut that down first";
        else if (!near.IsFull && count.Value > 0 && !near.IsClear()) text += "\nStep out of the doorway";
        else
        {
            if (!near.IsFull) text += count.Value > 0 ? "\nHold F to nail a plank" : "\nNo planks. Search the house or buy some.";
            if (near.Planks > 0 && !IsFull) text += "\nHold T to take one down";
        }

        Rect box = new Rect(Screen.width / 2f - 120, Screen.height * 0.6f + 122f, 240, 62);
        GUI.Box(box, text);
        if (!Busy) return;
        GUI.color = heldKey == KeyCode.F ? Color.yellow : Color.red;
        GUI.DrawTexture(new Rect(box.x, box.yMax + 4, box.width * progress, 6), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetList() => All.Clear();
}

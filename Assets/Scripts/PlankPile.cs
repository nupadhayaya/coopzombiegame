using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// A few planks lying around the house. Look at them and press E (see PlankBag).
public class PlankPile : NetworkBehaviour
{
    public static readonly List<PlankPile> All = new List<PlankPile>();

    [SerializeField] int planks = 2;
    [SerializeField] GameObject[] boards;       // one is hidden for each plank taken

    readonly NetworkVariable<int> left = new NetworkVariable<int>();

    public int Left => left.Value;

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        if (IsServer) left.Value = planks;
        left.OnValueChanged += OnChanged;
        Show();
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        left.OnValueChanged -= OnChanged;
    }

    // Host only. Gives up to this many, and says how many you got.
    public int Take(int most)
    {
        if (!IsServer) return 0;
        int taken = Mathf.Clamp(most, 0, left.Value);
        if (taken == left.Value) NetworkObject.Despawn();
        else left.Value -= taken;
        return taken;
    }

    void OnChanged(int before, int now) => Show();

    void Show()
    {
        for (int i = 0; i < boards.Length; i++) boards[i].SetActive(i < left.Value);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetList() => All.Clear();
}

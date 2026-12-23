using Unity.Netcode;
using UnityEngine;

// One pot of money for the whole team. Only the host can change it.
public class TeamCash : NetworkBehaviour
{
    public static TeamCash Instance { get; private set; }

    readonly NetworkVariable<int> cash = new NetworkVariable<int>();

    public override void OnNetworkSpawn()
    {
        Instance = this;
        if (IsServer) cash.Value = 0;
    }

    public override void OnNetworkDespawn()
    {
        if (Instance == this) Instance = null;
    }

    public int Amount => cash.Value;

    public void StartOver()
    {
        if (IsServer) cash.Value = 0;
    }

    public void Add(int amount)
    {
        if (IsServer) cash.Value += amount;
    }

    // Host only. Takes the money and says yes, or says no and takes nothing.
    public bool TrySpend(int amount)
    {
        if (!IsServer || cash.Value < amount) return false;
        cash.Value -= amount;
        return true;
    }

    void OnGUI()
    {
        if (IsSpawned && !JoinMenu.Paused)
            GUI.Box(new Rect(Screen.width / 2f - 60, 20, 120, 30), "Cash $" + cash.Value);
    }
}
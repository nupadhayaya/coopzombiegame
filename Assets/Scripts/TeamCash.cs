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

    public void Add(int amount)
    {
        if (IsServer) cash.Value += amount;
    }

    void OnGUI()
    {
        if (IsSpawned)
            GUI.Box(new Rect(Screen.width / 2f - 60, 20, 120, 30), "Cash $" + cash.Value);
    }
}
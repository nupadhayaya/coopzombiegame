using Unity.Netcode;
using UnityEngine;

// The host owns every player's health. At zero you go back to the start,
// until downing and reviving are built.
public class PlayerHealth : NetworkBehaviour
{
    [SerializeField] int maxHealth = 100;

    readonly NetworkVariable<int> health = new NetworkVariable<int>();

    public int Current => health.Value;
    public bool IsFull => health.Value >= maxHealth;

    public override void OnNetworkSpawn()
    {
        if (IsServer) health.Value = maxHealth;
    }

    // Host only.
    public void TakeDamage(int amount)
    {
        if (!IsServer) return;

        health.Value = Mathf.Max(0, health.Value - amount);
        if (health.Value > 0) return;

        health.Value = maxHealth;
        RespawnRpc();
    }

    // Host only.
    public void Heal(int amount)
    {
        if (IsServer) health.Value = Mathf.Min(maxHealth, health.Value + amount);
    }

    [Rpc(SendTo.Owner)]
    void RespawnRpc()
    {
        GetComponent<PlayerMove>().GoToStart();
    }

    void OnGUI()
    {
        if (!IsSpawned || !IsOwner) return;
        GUI.Box(new Rect(20, Screen.height - 50, 140, 30), "Health " + health.Value);
    }
}
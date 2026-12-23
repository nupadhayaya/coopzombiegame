using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// A dead zombie. It uses CarryBox, so players haul it with E. The host removes
// the oldest body when there are too many.
[RequireComponent(typeof(CarryBox))]
public class ZombieBody : NetworkBehaviour
{
    public const int MaxBodies = 20;
    public static readonly List<ZombieBody> All = new List<ZombieBody>();

    [SerializeField] float knockSpeed = 3f;

    readonly NetworkVariable<int> look = new NetworkVariable<int>(-1);
    BodyLooks looks;

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        looks = GetComponentInChildren<BodyLooks>(true);
        look.OnValueChanged += OnLookChanged;
        OnLookChanged(-1, look.Value);

        if (!IsServer || All.Count <= MaxBodies) return;

        ZombieBody oldest = All.Find(b => b != this && !b.GetComponent<CarryBox>().IsHeld);
        if (oldest != null) oldest.NetworkObject.Despawn();
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        look.OnValueChanged -= OnLookChanged;
    }

    void OnLookChanged(int before, int now)
    {
        if (looks != null) looks.Wear(now);
    }

    // Host only. It looks like the zombie it was.
    public void Knock(Vector3 direction, int zombieLook)
    {
        look.Value = zombieLook;
        Rigidbody body = GetComponent<Rigidbody>();
        body.linearVelocity = direction * knockSpeed + Vector3.up;
        body.angularVelocity = transform.right * -2f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetList() => All.Clear();
}

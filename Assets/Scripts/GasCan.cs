using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// A can of gas. It uses CarryBox, so you haul it with E, just like a body.
[RequireComponent(typeof(CarryBox))]
public class GasCan : NetworkBehaviour
{
    public static readonly List<GasCan> All = new List<GasCan>();

    public override void OnNetworkSpawn() => All.Add(this);

    public override void OnNetworkDespawn() => All.Remove(this);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetList() => All.Clear();
}

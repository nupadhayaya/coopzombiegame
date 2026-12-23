using Unity.Netcode;
using UnityEngine;

// Goes on the box. Needs a Rigidbody, a NetworkObject, a NetworkTransform
// (server authority) and a NetworkRigidbody. The host runs all the physics.
[RequireComponent(typeof(Rigidbody))]
public class CarryBox : NetworkBehaviour
{
    [SerializeField] float pull = 12f;
    [SerializeField] float maxSpeed = 10f;
    [SerializeField] float maxPickUpDistance = 4f;
    [SerializeField] Vector3 holdOffset = new Vector3(0f, 0.3f, 1.5f);

    Rigidbody body;
    Transform holder;      // only set on the host
    ulong holderClientId;

    public bool IsHeld => holder != null;   // host only

    void Awake()
    {
        body = GetComponent<Rigidbody>();
    }

    [Rpc(SendTo.Server)]
    public void PickUpRpc(RpcParams rpcParams = default)
    {
        if (holder != null) return;

        ulong clientId = rpcParams.Receive.SenderClientId;
        if (!NetworkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client)) return;
        if (client.PlayerObject == null) return;

        Transform player = client.PlayerObject.transform;
        if (Vector3.Distance(player.position, transform.position) > maxPickUpDistance) return;

        holder = player;
        holderClientId = clientId;
    }

    [Rpc(SendTo.Server)]
    public void DropRpc(RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId == holderClientId) holder = null;

    }
        [Rpc(SendTo.Server)]
     public void ThrowRpc(Vector3 velocity, RpcParams rpcParams = default)
    {
        if (holder == null || rpcParams.Receive.SenderClientId != holderClientId) return;

        holder = null;
        body.linearVelocity = Vector3.ClampMagnitude(velocity, 14f);
        body.angularVelocity = transform.right * 5f;
    }

    void FixedUpdate()
    {
        // If the holder disconnects, holder becomes null and the box falls.
        if (!IsSpawned || !IsServer || holder == null) return;

        Vector3 target = holder.TransformPoint(holdOffset);
        body.linearVelocity = Vector3.ClampMagnitude((target - body.position) * pull, maxSpeed);
        body.angularVelocity = Vector3.zero;
    }
}

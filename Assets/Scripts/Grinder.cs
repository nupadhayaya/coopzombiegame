using Unity.Netcode;
using UnityEngine;

// Put a body in the top: the team gets paid and a patty pops out.
[RequireComponent(typeof(NetworkObject))]
public class Grinder : NetworkBehaviour
{
    [SerializeField] float payRate = 1f;    // times what the body is worth (ZombieKind.cash)

    // Unity runs this once, when you add the script to an object.
    void Reset()
    {
        transform.position = new Vector3(3.5f, 0.5f, 3f);
        transform.localScale = new Vector3(1.6f, 1f, 1.6f);

        BoxCollider mouth = gameObject.AddComponent<BoxCollider>();
        mouth.isTrigger = true;
        mouth.center = new Vector3(0f, 1.25f, 0f);
        mouth.size = new Vector3(1f, 1.5f, 1f);
    }

    void OnTriggerEnter(Collider other)
    {
        if (!IsSpawned || !IsServer) return;

        ZombieBody body = other.GetComponentInParent<ZombieBody>();
        if (body == null || !body.IsSpawned) return;

        int cash = Mathf.RoundToInt(body.Worth * payRate);
        body.NetworkObject.Despawn();
        if (TeamCash.Instance != null) TeamCash.Instance.Add(cash);
    }

    [Rpc(SendTo.Everyone)]
    void PattyRpc()
    {
        GameObject patty = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        patty.name = "Patty";
        patty.transform.position = transform.position + transform.forward * 1.2f;
        patty.transform.localScale = new Vector3(0.4f, 0.04f, 0.4f);

        Destroy(patty.GetComponent<Collider>());
        patty.AddComponent<BoxCollider>();

        Renderer look = patty.GetComponent<Renderer>();
        look.material = GetComponent<Renderer>().sharedMaterial;
        look.material.color = new Color(0.35f, 0.18f, 0.1f);

        patty.AddComponent<Rigidbody>().linearVelocity = transform.forward * 2f + Vector3.up * 3f;
        Destroy(patty, 8f);
    }
}
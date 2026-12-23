using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

// The basic Shambler. The host does all the thinking and moving; other players
// only see the result.
[RequireComponent(typeof(NavMeshAgent))]
public class Zombie : NetworkBehaviour
{
    // Every living zombie, on every machine.
    public static readonly List<Zombie> Alive = new List<Zombie>();

    [SerializeField] Collider head;
    [SerializeField] NetworkObject bodyPrefab;

    [Header("Shambler (design doc 7.3)")]
    [SerializeField] int maxHealth = 100;
    [SerializeField] float walkSpeed = 2f;
    [SerializeField] int attackDamage = 10;
    [SerializeField] float attackRange = 1.5f;
    [SerializeField] float timeBetweenAttacks = 1f;
    [SerializeField] float timeBetweenDecisions = 0.25f;

    NavMeshAgent agent;
    PlayerHealth target;
    int health;             // host only
    float nextDecisionAt;
    float nextAttackAt;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
    }

    public override void OnNetworkSpawn()
    {
        Alive.Add(this);
        agent.enabled = IsServer;
        if (!IsServer) return;

        health = maxHealth;
        agent.speed = walkSpeed * Random.Range(0.85f, 1.15f);
        agent.stoppingDistance = attackRange * 0.8f;
        // Spread the thinking out so 30 zombies don't all decide on the same frame.
        nextDecisionAt = Time.time + Random.Range(0f, timeBetweenDecisions);
    }

    public override void OnNetworkDespawn()
    {
        Alive.Remove(this);
    }

    public bool IsHead(Collider hit) => hit == head;

    void Update()
    {
        if (!IsSpawned || !IsServer) return;

        if (Time.time >= nextDecisionAt)
        {
            nextDecisionAt = Time.time + timeBetweenDecisions;
            target = NearestPlayer();
            if (target != null && agent.isOnNavMesh) agent.SetDestination(target.transform.position);
        }

        if (target == null) return;

        Vector3 toTarget = target.transform.position - transform.position;
        toTarget.y = 0f;
        if (toTarget.magnitude > attackRange) return;

        if (toTarget.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(toTarget), 360f * Time.deltaTime);

        if (Time.time >= nextAttackAt)
        {
            nextAttackAt = Time.time + timeBetweenAttacks;
            target.TakeDamage(attackDamage);
        }
    }

    PlayerHealth NearestPlayer()
    {
        PlayerHealth nearest = null;
        float best = float.MaxValue;
        foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null) continue;
            float distance = (client.PlayerObject.transform.position - transform.position).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            nearest = client.PlayerObject.GetComponent<PlayerHealth>();
        }
        return nearest;
    }

    // Host only.
    public void TakeDamage(int amount, Vector3 direction)
    {
        if (!IsServer || health <= 0) return;

        health -= amount;
        if (health > 0) return;

        NetworkObject body = NetworkManager.SpawnManager.InstantiateAndSpawn(bodyPrefab,
            position: transform.position + Vector3.up * 0.9f, rotation: transform.rotation);
        body.GetComponent<ZombieBody>().Knock(direction);
        NetworkObject.Despawn();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetList() => Alive.Clear();
}

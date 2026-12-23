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

    [Header("Spreading out")]
    [SerializeField] float speedVariation = 0.3f;       // 0.3 means up to 30% slower or faster
    [SerializeField] float personalSpace = 0.55f;
    [SerializeField] float flankAmount = 0.5f;          // 0 walks straight at you
    [SerializeField] float maxFlankDistance = 5f;
    [SerializeField] float commitDistance = 3.5f;       // closer than this, go straight in

    [Header("Windows")]
    [SerializeField] float climbSeconds = 1.4f;         // time to get through one
    [SerializeField] float climbHeight = 0.85f;

    NavMeshAgent agent;
    PlayerHealth target;
    int health;             // host only
    float nextDecisionAt;
    float nextAttackAt;
    Vector3 flankSide;
    bool climbing;
    float climbTimer;
    Vector3 climbFrom, climbTo;
    Barricade boards;       // what's in the way, if anything
    float nextWanderAt;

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
        agent.autoTraverseOffMeshLink = false;  // we climb through windows ourselves
        agent.speed = walkSpeed * Random.Range(1f - speedVariation, 1f + speedVariation);
        agent.radius = personalSpace;
        agent.avoidancePriority = Random.Range(30, 70);
        float angle = Random.Range(0f, Mathf.PI * 2f);
        flankSide = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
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

        if (climbing)
        {
            Climb();
            return;
        }

        if (Time.time >= nextDecisionAt)
        {
            nextDecisionAt = Time.time + timeBetweenDecisions;
            target = NearestPlayer();
            if (target != null && agent.isOnNavMesh) agent.SetDestination(PickDestination());
            else if (target == null) Wander();
        }

        if (target != null && !target.IsUp) target = null;
        boards = target != null ? Barricade.Between(transform.position, target.transform.position) : null;
        if (agent.isOnNavMesh) agent.isStopped = boards != null;
        if (target == null) return;

        // Planks in the way: break them first.
        if (boards != null)
        {
            Vector3 toBoards = boards.transform.position - transform.position;
            toBoards.y = 0f;
            Face(toBoards);
            if (agent.isOnNavMesh) agent.Move(boards.PushBack(transform.position) * Time.deltaTime);
            if (Time.time >= nextAttackAt)
            {
                nextAttackAt = Time.time + timeBetweenAttacks;
                boards.TakeDamage(attackDamage);
            }
            return;
        }

        if (agent.isOnOffMeshLink)
        {
            StartClimb();
            return;
        }

        Vector3 toTarget = target.transform.position - transform.position;
        toTarget.y = 0f;
        if (toTarget.magnitude > attackRange) return;

        Face(toTarget);

        if (Time.time >= nextAttackAt && CanReach(target.transform.position))
        {
            nextAttackAt = Time.time + timeBetweenAttacks;
            target.TakeDamage(attackDamage);
        }
    }

    // Up and over the window sill, slowly. They can't hit you until they're through.
    void StartClimb()
    {
        climbing = true;
        climbTimer = 0f;
        climbFrom = transform.position;
        climbTo = agent.currentOffMeshLinkData.endPos + Vector3.up * agent.baseOffset;
    }

    void Climb()
    {
        climbTimer += Time.deltaTime;
        float t = Mathf.Clamp01(climbTimer / climbSeconds);
        Vector3 along = climbTo - climbFrom;
        along.y = 0f;
        Face(along);
        transform.position = Vector3.Lerp(climbFrom, climbTo, t)
            + Vector3.up * (Mathf.Sin(t * Mathf.PI) * climbHeight);
        if (t < 1f) return;

        climbing = false;
        agent.CompleteOffMeshLink();
    }

    void Face(Vector3 direction)
    {
        if (direction.sqrMagnitude < 0.01f) return;
        transform.rotation = Quaternion.RotateTowards(transform.rotation,
            Quaternion.LookRotation(direction), 360f * Time.deltaTime);
    }

    // No hitting people through walls.
    bool CanReach(Vector3 player)
    {
        const int world = ~((1 << GameLayers.Player) | (1 << GameLayers.Zombie) | (1 << GameLayers.Body) | (1 << 2));
        return !Physics.Linecast(transform.position + Vector3.up * 1.4f, player + Vector3.up * 0.4f,
            world, QueryTriggerInteraction.Ignore);
    }

    // Each zombie heads for its own spot around the player, so they arrive from
    // different sides instead of in one clump.
    Vector3 PickDestination()
    {
        Vector3 player = target.transform.position;
        if (!NavMesh.SamplePosition(player, out NavMeshHit ground, 3f, NavMesh.AllAreas)) return player;

        float distance = Vector3.Distance(transform.position, player);
        if (distance < commitDistance) return ground.position;

        float flank = Mathf.Min(distance * flankAmount, maxFlankDistance);
        Vector3 spot = ground.position + flankSide * flank;

        // Stop at walls, so nobody takes a long detour to reach the other side.
        return NavMesh.Raycast(ground.position, spot, out NavMeshHit wall, NavMesh.AllAreas) ? wall.position : spot;
    }

    // Nobody left standing, so drift off somewhere in a straight line.
    void Wander()
    {
        if (Time.time < nextWanderAt || !agent.isOnNavMesh || agent.isOnOffMeshLink) return;
        nextWanderAt = Time.time + Random.Range(2.5f, 5f);

        Vector2 way = Random.insideUnitCircle.normalized * Random.Range(4f, 9f);
        Vector3 spot = transform.position + new Vector3(way.x, 0f, way.y);
        if (NavMesh.Raycast(transform.position, spot, out NavMeshHit wall, NavMesh.AllAreas)) spot = wall.position;
        if (Barricade.Blocks(transform.position, spot)) agent.ResetPath();
        else agent.SetDestination(spot);
    }

    PlayerHealth NearestPlayer()
    {
        PlayerHealth nearest = null;
        float best = float.MaxValue;
        foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null) continue;
            PlayerHealth player = client.PlayerObject.GetComponent<PlayerHealth>();
            if (!player.IsUp) continue;     // they lose interest once you're down
            float distance = (client.PlayerObject.transform.position - transform.position).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            nearest = player;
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
        BodyLooks looks = GetComponentInChildren<BodyLooks>(true);
        body.GetComponent<ZombieBody>().Knock(direction, looks != null ? looks.Look : -1);
        NetworkObject.Despawn();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetList() => Alive.Clear();
}
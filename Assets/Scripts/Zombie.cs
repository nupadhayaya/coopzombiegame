using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

// Every type of zombie. ZombieKind has their numbers. The host does all the thinking
// and moving; other players only see the result.
[RequireComponent(typeof(NavMeshAgent))]
public class Zombie : NetworkBehaviour
{
    // Every living zombie, on every machine.
    public static readonly List<Zombie> Alive = new List<Zombie>();

    [SerializeField] NetworkObject bodyPrefab;

    [Header("The types (design doc 7.3)")]
    [SerializeField] ZombieKind[] kinds = ZombieKind.Defaults();
    [SerializeField] float attackRange = 1.5f;
    [SerializeField] float timeBetweenDecisions = 0.25f;

    [Header("Lurching Shamblers")]
    [SerializeField] float lurchChance = 0.4f;          // how many of them do this
    [SerializeField] float lurchSpeed = 2.1f;           // times their normal speed
    [SerializeField] float lurchSeconds = 1.1f;

    [Header("Bloater burst")]
    [SerializeField] float burstReach = 3.6f;
    [SerializeField] int burstDamage = 15;
    [SerializeField] int burstDamageToZombies = 60;
    [SerializeField] float burstPush = 7f;
    [SerializeField] float knockedDownSeconds = 1.1f;

    [Header("Howler scream")]
    [SerializeField] float screamSight = 15f;           // it screams when it sees you this close
    [SerializeField] float screamReach = 32f;           // how far away others hear it
    [SerializeField] float screamSeconds = 1.8f;        // shoot it during this to stop it
    [SerializeField] float screamAgain = 14f;
    [SerializeField] float rageSeconds = 8f;
    [SerializeField] float rageSpeed = 1.45f;

    [Header("Where you shoot it (1 is normal damage)")]
    [SerializeField] float headDamage = 2f;
    [SerializeField] float armDamage = 0.6f;
    [SerializeField] float legDamage = 0.7f;
    [SerializeField] int limbHealth = 45;               // damage to one arm or leg before it comes off
    [SerializeField] float crawlSpeed = 0.9f;           // after losing a leg
    [SerializeField] float jawChance = 0.45f;           // a headshot that doesn't kill can take the jaw
    [SerializeField] float staggerSeconds = 0.35f;
    [SerializeField] float staggerAgain = 0.9f;         // it can't be stopped again sooner than this
    [SerializeField] float shove = 1.5f;                // how hard a bullet pushes it, in meters per second

    [Header("Spreading out")]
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
    float hitAt = -1f;      // when the swing it started will land
    bool swingingAtBoards;
    float staggerUntil;
    float nextStaggerAt;
    Vector3 pushed;         // sliding back from a shot
    readonly int[] limbHurt = new int[4];

    // What it has lost (BodyLooks.Lost), and whether it's halfway through a window.
    readonly NetworkVariable<int> lost = new NetworkVariable<int>();
    readonly NetworkVariable<bool> climbingNow = new NetworkVariable<bool>();
    readonly NetworkVariable<ZombieType> type = new NetworkVariable<ZombieType>();

    ZombieType startType;   // set before it spawns
    ZombieKind kind;
    float size = 1f;
    float normalSpeed;
    bool lurches;
    float lurchUntil, nextLurchAt;
    float ragingUntil;
    float weaveAt;
    float screamDoneAt = -1f;
    float nextScreamAt;

    ZombieAnimator motion;
    Vector3 lastHitDirection = Vector3.forward;

    public BodyLooks Looks { get; private set; }
    public bool Climbing => climbingNow.Value;
    public ZombieType Type => type.Value;
    public ZombieKind Kind => kind;
    public float Size => size;
    BodyLooks.Lost Missing => (BodyLooks.Lost)lost.Value;
    bool Crawling => (Missing & (BodyLooks.Lost.LegL | BodyLooks.Lost.LegR)) != 0;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        Looks = GetComponentInChildren<BodyLooks>(true);
        motion = GetComponent<ZombieAnimator>();
    }

    public override void OnNetworkSpawn()
    {
        Alive.Add(this);
        if (IsServer)
        {
            type.Value = startType;
            if (startType == ZombieType.Crawler)
                lost.Value = (int)(Random.value < 0.4f ? BodyLooks.Lost.LegL | BodyLooks.Lost.LegR : Random.value < 0.5f ? BodyLooks.Lost.LegL : BodyLooks.Lost.LegR);
        }

        // Its size and outfit come from its ID, so every screen agrees.
        kind = kinds[Mathf.Min((int)type.Value, kinds.Length - 1)];
        System.Random dice = new System.Random((int)(NetworkObjectId * 6101 % int.MaxValue));
        float bigness = (float)dice.NextDouble() * 2f - 1f;     // -1 is the smallest, 1 the biggest
        size = kind.size * (1f + bigness * kind.sizeVaries);
        if (Looks != null && Looks.Outfits > 0)
        {
            Looks.transform.localScale = Vector3.one * size;
            Looks.Girth = kind.girth;
            Looks.Wear(kind.outfits[dice.Next(kind.outfits.Length)]);
            Looks.Lose(Missing, Vector3.zero, false);
            if (motion != null) motion.Begin(this, Looks, NetworkObjectId);
        }
        FitCollider();

        agent.enabled = IsServer;
        lost.OnValueChanged += OnLost;
        if (!IsServer) return;

        // Big ones take more and move slower. Small ones are the other way around.
        health = Mathf.RoundToInt(kind.health * (1f + bigness * 0.25f));
        normalSpeed = kind.speed * (1f - bigness * 0.12f) * Random.Range(1f - kind.speedVaries, 1f + kind.speedVaries);
        lurches = type.Value == ZombieType.Shambler && Random.value < lurchChance;
        nextLurchAt = Time.time + Random.Range(1f, 5f);
        nextScreamAt = Time.time + 1f;
        agent.autoTraverseOffMeshLink = false;  // we climb through windows ourselves
        agent.speed = normalSpeed;
        agent.acceleration = type.Value == ZombieType.Runner ? 14f : 8f;
        agent.angularSpeed = type.Value == ZombieType.Bloater ? 90f : type.Value == ZombieType.Runner ? 420f : 200f;
        agent.radius = personalSpace * Mathf.Clamp(kind.girth, 0.9f, 1.3f);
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
        lost.OnValueChanged -= OnLost;
    }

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
        bool staggered = Time.time < staggerUntil;
        bool screaming = Scream(staggered);
        if (agent.isOnNavMesh)
        {
            SetPace();
            agent.isStopped = boards != null || staggered || hitAt > 0f || screaming;
            if (pushed.sqrMagnitude > 0.01f && !agent.isOnOffMeshLink) agent.Move(pushed * Time.deltaTime);
        }
        pushed = Vector3.MoveTowards(pushed, Vector3.zero, 6f * Time.deltaTime);
        if (staggered)
        {
            hitAt = -1f;        // you interrupted it
            return;
        }
        if (target == null || screaming)
        {
            hitAt = -1f;
            if (target != null) Face(target.transform.position - transform.position);
            return;
        }
        if (hitAt > 0f)
        {
            FinishSwing();
            return;
        }

        // Planks in the way: break them first.
        if (boards != null)
        {
            Vector3 toBoards = boards.transform.position - transform.position;
            toBoards.y = 0f;
            Face(toBoards);
            if (agent.isOnNavMesh) agent.Move(boards.PushBack(transform.position) * Time.deltaTime);
            if (Time.time >= nextAttackAt)
            {
                Swing(true);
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
            Swing(false);
        }
    }

    // Everyone sees it raise its arms first, so there's a moment to back away.
    void Swing(bool atBoards)
    {
        nextAttackAt = Time.time + kind.timeBetweenAttacks;
        hitAt = Time.time + kind.windUp;
        swingingAtBoards = atBoards;
        SwingRpc();
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void SwingRpc()
    {
        if (motion != null) motion.Swing(kind.windUp);
    }

    void FinishSwing()
    {
        Vector3 toTarget = target.transform.position - transform.position;
        toTarget.y = 0f;
        if (!swingingAtBoards) Face(toTarget);
        if (Time.time < hitAt) return;
        hitAt = -1f;

        // One arm hits less hard. With none, all it can do is bite.
        int arms = ((Missing & BodyLooks.Lost.ArmL) == 0 ? 1 : 0) + ((Missing & BodyLooks.Lost.ArmR) == 0 ? 1 : 0);
        int damage = Mathf.Max(1, Mathf.RoundToInt(kind.damage * (swingingAtBoards ? kind.boardDamage : 1f) * (arms == 2 ? 1f : arms == 1 ? 0.7f : 0.4f)));
        if (swingingAtBoards)
        {
            if (boards != null) boards.TakeDamage(damage);
        }
        else if (toTarget.magnitude <= attackRange * 1.15f && CanReach(target.transform.position)) target.TakeDamage(damage);
    }

    // Up and over the window sill, slowly. They can't hit you until they're through.
    void StartClimb()
    {
        climbing = true;
        climbingNow.Value = true;
        hitAt = -1f;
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
        climbingNow.Value = false;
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
        // Runners weave from side to side, so they're hard to hit.
        if (type.Value == ZombieType.Runner && Time.time >= weaveAt)
        {
            weaveAt = Time.time + Random.Range(0.5f, 1.1f);
            Vector3 ahead = target.transform.position - transform.position;
            flankSide = Vector3.Cross(Vector3.up, ahead).normalized * (Vector3.Dot(flankSide, Vector3.Cross(Vector3.up, ahead)) > 0f ? -1f : 1f);
        }

        Vector3 player = target.transform.position;
        if (!NavMesh.SamplePosition(player, out NavMeshHit ground, 3f, NavMesh.AllAreas)) return player;

        float distance = Vector3.Distance(transform.position, player);
        if (distance < commitDistance || Time.time < ragingUntil) return ground.position;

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

    // Host only, before spawning.
    public void Become(ZombieType which) => startType = which;

    // How fast it goes right now.
    void SetPace()
    {
        float pace = Crawling && type.Value != ZombieType.Crawler ? crawlSpeed : normalSpeed;
        if (Time.time < ragingUntil) pace = Mathf.Min(pace * rageSpeed, 5.6f);
        else if (lurches && !Crawling && target != null)
        {
            // Shuffles along, then suddenly comes at you.
            if (Time.time >= nextLurchAt)
            {
                lurchUntil = Time.time + lurchSeconds;
                nextLurchAt = lurchUntil + Random.Range(3f, 6.5f);
            }
            if (Time.time < lurchUntil) pace *= lurchSpeed;
        }
        agent.speed = pace;
    }

    // ---- Howler ----

    // True while it's busy screaming.
    bool Scream(bool staggered)
    {
        if (type.Value != ZombieType.Howler) return false;
        if (screamDoneAt > 0f)
        {
            if (staggered) screamDoneAt = -1f;      // shot in the middle of it
            else if (Time.time >= screamDoneAt)
            {
                screamDoneAt = -1f;
                foreach (Zombie other in Alive)
                    if (Vector3.Distance(other.transform.position, transform.position) <= screamReach) other.ragingUntil = Time.time + rageSeconds;
            }
            return screamDoneAt > 0f;
        }

        if (staggered || target == null || Time.time < nextScreamAt || climbing) return false;
        Vector3 toTarget = target.transform.position - transform.position;
        if (toTarget.magnitude > screamSight || !CanReach(target.transform.position)) return false;
        screamDoneAt = Time.time + screamSeconds;
        nextScreamAt = Time.time + screamAgain;
        ScreamRpc();
        return true;
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void ScreamRpc()
    {
        if (motion != null) motion.Scream(screamSeconds);
        Effects.Sound(Effects.Noise.Howl, transform.position + Vector3.up * 1.6f);
        foreach (PlayerHealth player in PlayerHealth.All)
            if (player.IsOwner && Vector3.Distance(player.transform.position, transform.position) < screamSight) player.Rattle(0.45f);
    }

    // ---- Bloater ----

    // Host only. Hurts and floors everyone close by, zombies too.
    void Burst()
    {
        Vector3 center = transform.position + Vector3.up;
        foreach (PlayerHealth player in PlayerHealth.All)
        {
            Vector3 away = player.transform.position - center;
            if (away.magnitude > burstReach || !CanReach(player.transform.position)) continue;
            away.y = 0f;
            player.TakeDamage(burstDamage);
            if (player.IsUp) player.KnockDown(away.normalized * burstPush, knockedDownSeconds);
        }
        foreach (Zombie other in Alive.ToArray())       // a copy, because this can kill some
        {
            if (other == this || !other.IsSpawned) continue;
            Vector3 away = other.transform.position - transform.position;
            if (away.magnitude <= burstReach) other.TakeHit(Bone.Torso, burstDamageToZombies, Vector3.up * 0.3f, away.normalized, true, PlayerHealth.NoOne);
        }
    }

    // Host only. spot is measured from the bone, so it's right on everyone's screen.
    public void TakeHit(Bone part, int damage, Vector3 spot, Vector3 direction, bool blunt, ulong shooter)
    {
        if (!IsServer || health <= 0) return;

        int limb = LimbOf(part);
        bool head = part == Bone.Head || part == Bone.Jaw;
        float share = blunt ? 1f : head ? headDamage : limb < 0 ? 1f : limb < 2 ? armDamage : legDamage;
        health -= Mathf.RoundToInt(damage * share);

        BodyLooks.Lost now = Missing;
        if (limb >= 0 && !blunt)
        {
            limbHurt[limb] += damage;
            if (limbHurt[limb] >= limbHealth * Mathf.Max(1f, kind.health / 100f)) now |= (BodyLooks.Lost)(1 << limb);
        }
        if (head && !blunt)
        {
            if (health <= 0) now |= BodyLooks.Lost.Head;
            else if (Random.value < jawChance) now |= BodyLooks.Lost.Jaw;
        }

        if (health <= 0)
        {
            Die(now, part, spot, direction);
            return;
        }

        lastHitDirection = direction;
        HurtRpc((byte)part, spot, direction, blunt, shooter);
        lost.Value = (int)now;

        Vector3 flat = new Vector3(direction.x, 0f, direction.z).normalized;
        pushed = flat * ((blunt ? shove * 2.4f : shove) * Mathf.Min(1f, kind.staggers));
        if (Time.time < nextStaggerAt || kind.staggers <= 0f) return;
        staggerUntil = Time.time + staggerSeconds * (blunt || head ? 1.6f : limb >= 2 ? 1.4f : limb >= 0 ? 0.5f : 1f) * kind.staggers;
        if (type.Value == ZombieType.Runner && limb >= 2) staggerUntil += 0.5f;      // it was running on that
        nextStaggerAt = staggerUntil + staggerAgain;
    }

    // Left arm, right arm, left leg, right leg, or -1.
    static int LimbOf(Bone part)
    {
        if (part >= Bone.LegR) return 3;
        if (part >= Bone.LegL) return 2;
        if (part >= Bone.ArmR) return 1;
        return part >= Bone.ArmL ? 0 : -1;
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
    void HurtRpc(byte part, Vector3 spot, Vector3 direction, bool blunt, ulong shooter)
    {
        lastHitDirection = direction;
        if (NetworkManager.LocalClientId == shooter) return;    // already saw it, the moment they fired
        ShowHit((Bone)part, Looks.Bones[part].TransformPoint(spot), direction, blunt);
    }

    // The flinch, the blood and the wound. Only for looks.
    public void ShowHit(Bone part, Vector3 point, Vector3 direction, bool blunt)
    {
        if (Looks == null) return;
        if (motion != null) motion.Hit(part, point, direction, blunt ? 1.5f : 1f);
        if (blunt)
        {
            Effects.Blood(point, direction, 0.35f);
            return;
        }
        if (motion != null && (part <= Bone.Jaw)) motion.StopScream();
        Effects.Blood(point, direction, part == Bone.Head ? 1.5f : 1f);
        Looks.MarkWound(part, point, direction);
    }

    // On every machine, when something comes off.
    void OnLost(int before, int now)
    {
        if (Looks != null) Looks.Lose((BodyLooks.Lost)now, lastHitDirection, true);
        FitCollider();
    }

    // What people bump into. Crawlers are low enough to jump over.
    void FitCollider()
    {
        if (!TryGetComponent(out CapsuleCollider body)) return;
        body.height = Crawling ? 0.7f : 1.5f * size;
        body.radius = Mathf.Min(0.32f * size * Mathf.Lerp(1f, kind.girth, 0.4f), 0.45f);
        body.center = Vector3.up * (body.height * 0.5f);
    }

    void Die(BodyLooks.Lost missing, Bone part, Vector3 spot, Vector3 direction)
    {
        // Crawlers die lying down. The rest fall over from where they stood.
        Vector3 place = transform.position + (Crawling ? transform.forward * -0.5f + Vector3.up * 0.3f : Vector3.up * (0.9f * size));
        Quaternion turn = Crawling ? transform.rotation * Quaternion.Euler(84f, 0f, 0f) : transform.rotation;

        bool bursts = type.Value == ZombieType.Bloater;
        ZombieBody body = Instantiate(bodyPrefab, place, turn).GetComponent<ZombieBody>();
        body.Remember(this, (int)missing, part, spot, direction, !Crawling);
        body.NetworkObject.Spawn();
        body.Knock(direction, part);
        if (bursts) Burst();
        NetworkObject.Despawn();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetList() => Alive.Clear();
}
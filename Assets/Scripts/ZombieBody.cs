using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// A dead zombie. It uses CarryBox, so players haul it with E. The host removes
// the oldest body when there are too many. It starts in the zombie's last pose with
// the same wounds, then goes limp. Only its position goes over the network.
[RequireComponent(typeof(CarryBox))]
public class ZombieBody : NetworkBehaviour
{
    public const int MaxBodies = 20;
    public static readonly List<ZombieBody> All = new List<ZombieBody>();

    [SerializeField] float knockSpeed = 2.4f;
    [SerializeField] float limpness = 5f;           // how quickly it goes slack
    [SerializeField] float dangle = 65f;            // degrees the limbs hang when it's carried

    readonly NetworkVariable<int> look = new NetworkVariable<int>(-1);
    readonly NetworkVariable<int> lost = new NetworkVariable<int>();
    readonly NetworkVariable<ulong> wasZombie = new NetworkVariable<ulong>();
    readonly NetworkVariable<byte> lastHit = new NetworkVariable<byte>();
    readonly NetworkVariable<Vector3> lastSpot = new NetworkVariable<Vector3>();
    readonly NetworkVariable<Vector3> lastWay = new NetworkVariable<Vector3>();
    readonly NetworkVariable<bool> stood = new NetworkVariable<bool>();
    readonly NetworkVariable<float> size = new NetworkVariable<float>(1f);
    readonly NetworkVariable<bool> burst = new NetworkVariable<bool>();

    // Set before it spawns, so everyone gets it together with the body.
    int startLook, startLost;
    ulong startZombie;
    byte startHit;
    Vector3 startSpot, startWay;
    bool startStood, startBurst;
    float startSize = 1f;

    public int Worth { get; private set; } = 10;     // host only, at the grinder

    BodyLooks looks;
    readonly Quaternion[] slack = new Quaternion[BodyRig.Bones];
    readonly Quaternion[] rest = new Quaternion[BodyRig.Bones];
    float hang;
    float nextCheckAt;
    bool offGround;

    // Host only, before spawning.
    public void Remember(Zombie zombie, int missing, Bone part, Vector3 spot, Vector3 direction, bool standing)
    {
        startLook = zombie.Looks != null ? zombie.Looks.Look : -1;
        startSize = zombie.Size;
        startBurst = zombie.Type == ZombieType.Bloater;
        Worth = zombie.Kind.cash;
        startLost = missing;
        startZombie = zombie.NetworkObjectId;
        startHit = (byte)part;
        startSpot = spot;
        startWay = direction;
        startStood = standing;
    }

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        if (IsServer)
        {
            look.Value = startLook;
            lost.Value = startLost;
            wasZombie.Value = startZombie;
            lastHit.Value = startHit;
            lastSpot.Value = startSpot;
            lastWay.Value = startWay;
            stood.Value = startStood;
            size.Value = startSize;
            burst.Value = startBurst;
        }
        looks = GetComponentInChildren<BodyLooks>(true);
        if (looks != null && look.Value >= 0) BecomeCorpse();

        if (!IsServer || All.Count <= MaxBodies) return;

        ZombieBody oldest = All.Find(b => b != this && !b.GetComponent<CarryBox>().IsHeld);
        if (oldest != null) oldest.NetworkObject.Despawn();
    }

    void BecomeCorpse()
    {
        looks.transform.localScale = Vector3.one * size.Value;
        looks.transform.localPosition = Vector3.down * (0.9f * size.Value);
        CapsuleCollider shape = GetComponent<CapsuleCollider>();
        shape.height = 1.8f * size.Value;
        if (burst.Value) shape.radius = 0.27f;      // it doesn't lie flat
        GoLimp();
        looks.Wear(look.Value);

        // The zombie is still here for one more moment, so copy it.
        Zombie zombie = Zombie.Alive.Find(z => z.NetworkObjectId == wasZombie.Value);
        BodyLooks.Lost missing = (BodyLooks.Lost)lost.Value;
        if (zombie == null || zombie.Looks == null)
        {
            looks.Lose(missing, Vector3.zero, false);
            for (int i = 0; i < BodyRig.Bones; i++) rest[i] = slack[i];
            return;
        }

        looks.Lose(zombie.Looks.Missing, Vector3.zero, false);
        looks.TakeOver(zombie.Looks);
        if (!stood.Value)
        {
            looks.Bones[0].localPosition = BodyRig.RestOf(0);
            looks.Bones[0].localRotation = Quaternion.identity;
        }
        for (int i = 0; i < BodyRig.Bones; i++) rest[i] = looks.Bones[i].localRotation;

        Bone part = (Bone)lastHit.Value;
        Vector3 point = looks.Bones[(int)part].TransformPoint(lastSpot.Value);
        Effects.Blood(point, lastWay.Value, 1.8f);
        looks.MarkWound(part, point, lastWay.Value);
        looks.Lose(missing, lastWay.Value, true);
        if (!burst.Value) return;
        Effects.Burst(looks.Bones[(int)Bone.Torso].TransformPoint(0f, 0.18f, 0.15f));
        looks.OpenBelly();
    }

    // Every body goes slack its own way, the same on every screen.
    void GoLimp()
    {
        System.Random dice = new System.Random((int)(NetworkObjectId * 104729 % int.MaxValue));
        for (int i = 0; i < BodyRig.Bones; i++) slack[i] = Quaternion.identity;
        slack[(int)Bone.Torso] = Quaternion.Euler(Range(dice, -4f, 10f), Range(dice, -10f, 10f), Range(dice, -8f, 8f));
        slack[(int)Bone.Head] = Quaternion.Euler(Range(dice, -18f, 12f), Range(dice, -55f, 55f), Range(dice, -18f, 18f));
        slack[(int)Bone.Jaw] = Quaternion.Euler(Range(dice, 10f, 24f), 0f, Range(dice, -6f, 6f));
        for (int s = -1; s <= 1; s += 2)
        {
            int arm = s < 0 ? (int)Bone.ArmL : (int)Bone.ArmR;
            int leg = s < 0 ? (int)Bone.LegL : (int)Bone.LegR;
            slack[arm] = Quaternion.Euler(Range(dice, -10f, 10f), Range(dice, -30f, 30f), s * Range(dice, 12f, 130f));
            slack[arm + 1] = Quaternion.Euler(0f, 0f, s * Range(dice, -70f, 10f));
            slack[arm + 2] = Quaternion.Euler(Range(dice, -25f, 25f), 0f, s * Range(dice, -20f, 20f));
            slack[leg] = Quaternion.Euler(Range(dice, -8f, 8f), s * Range(dice, 0f, 35f), s * Range(dice, 4f, 26f));
            slack[leg + 1] = Quaternion.Euler(Range(dice, 0f, 14f), 0f, s * Range(dice, -40f, 0f));
            slack[leg + 2] = Quaternion.Euler(Range(dice, 20f, 40f), 0f, 0f);
        }
    }

    static float Range(System.Random dice, float from, float to) => Mathf.Lerp(from, to, (float)dice.NextDouble());

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
    }

    void LateUpdate()
    {
        if (!IsSpawned || looks == null || looks.Look < 0) return;

        if (Time.time >= nextCheckAt)
        {
            nextCheckAt = Time.time + 0.12f;
            offGround = !Physics.Raycast(transform.position, Vector3.down, 0.55f, GameLayers.World, QueryTriggerInteraction.Ignore);
        }
        hang = Mathf.MoveTowards(hang, offGround ? 1f : 0f, 3f * Time.deltaTime);

        float ease = BodyRig.Ease(limpness);
        for (int i = 1; i < BodyRig.Bones; i++) rest[i] = Quaternion.Slerp(rest[i], slack[i], ease);
        looks.Bones[0].localPosition = Vector3.Lerp(looks.Bones[0].localPosition, BodyRig.RestOf(0), ease);
        looks.Bones[0].localRotation = Quaternion.Slerp(looks.Bones[0].localRotation, Quaternion.identity, ease);

        for (int i = 1; i < BodyRig.Bones; i++)
        {
            Transform bone = looks.Bones[i];
            bone.localRotation = Quaternion.Slerp(bone.localRotation, rest[i], hang > 0f ? BodyRig.Ease(12f) : 1f);
            if (hang <= 0f || !Dangles((Bone)i)) continue;
            Vector3 along = bone.rotation * ((Bone)i == Bone.Head ? Vector3.up : Vector3.down);
            Vector3 down = Vector3.RotateTowards(along, Vector3.down, dangle * Mathf.Deg2Rad * hang * BodyRig.Ease(12f), 0f);
            bone.rotation = Quaternion.FromToRotation(along, down) * bone.rotation;
        }
    }

    static bool Dangles(Bone bone)
    {
        return bone == Bone.Head || bone == Bone.ArmL || bone == Bone.ArmR || bone == Bone.ForeL || bone == Bone.ForeR
            || bone == Bone.LegL || bone == Bone.LegR || bone == Bone.ShinL || bone == Bone.ShinR;
    }

    // Host only. It falls the way the shot was going. A leg shot folds it, a headshot drops it.
    public void Knock(Vector3 direction, Bone part)
    {
        Rigidbody body = GetComponent<Rigidbody>();
        bool head = part == Bone.Head || part == Bone.Jaw;
        body.linearVelocity = direction * (head ? knockSpeed * 0.6f : knockSpeed) + Vector3.up * 0.5f;
        body.angularVelocity = Vector3.Cross(Vector3.up, direction) * (part >= Bone.LegL ? -2f : head ? 3f : 2.2f) + Vector3.up * Random.Range(-1f, 1f);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetList() => All.Clear();
}

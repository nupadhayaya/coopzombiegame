using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// Who you are and how your body moves, as everyone else sees it. Your own machine sends
// where you look and what you're doing. The steps come from how far you moved.
public class CrewAnimator : NetworkBehaviour
{
    public static readonly List<CrewAnimator> All = new List<CrewAnimator>();

    // In the order of the outfits on the Player prefab.
    public static readonly string[] Names = { "Chad", "Becky", "Handy", "Earth's Last Defender (Doug)", "Serial Chud", "Tweaker" };
    public static readonly string[] About =
    {
        "Accepted offer to play for ASU. Plans changed.",
        "Took some community college classes for biology, county's last nurse if you can call her that.",
        "Killed his wife, not because she got bit or anything, just had a long day at work.",
        "Used to be mall cop. Company rejected his application but he still showed up.",
        "Not allowed near playgrounds or schools, he should've died a while ago tbh.",
        "Homeless dude, on crack, here for the love of the game."
    };

    // For small spaces.
    public static string ShortName(int character) => character == 3 ? "Doug" : Names[character];

    // How much each one fidgets while standing around. The Tweaker can't keep still.
    static readonly float[] Restless = { 0f, 0f, 0f, 0f, 0f, 1f };

    [SerializeField] BodyLooks looks;
    [SerializeField] PistolModel pistol;            // the one in the character's hand
    [SerializeField] float follow = 26f;            // lower is smoother, higher is snappier

    [System.Flags]
    enum Doing : byte { Nothing = 0, Sprinting = 1, Sliding = 2, Carrying = 4, Helping = 8, Working = 16, Floored = 32 }

    readonly NetworkVariable<int> character = new NetworkVariable<int>(-1);
    readonly NetworkVariable<sbyte> aim = new NetworkVariable<sbyte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    readonly NetworkVariable<byte> doing = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    PlayerMove move;
    PlayerHealth health;
    PlankBag planks;
    Gun gun;
    Vector3 lastPosition;
    Vector3 speed;              // smoothed, measured from the body
    float phase;                // goes up by one for every two steps
    float pitch;
    float sprint, slide, kneel, reach, limp;
    float kick;
    float slideBack;
    float reloadAt = -10f, reloadTime = 1f;
    float settleUntil;          // a slow blend after falling down or getting up
    int lastHealth;
    bool wasFloored;
    Vector3 flinch, flinchSpeed;

    public int Character => character.Value;
    public BodyLooks Looks => looks;

    // The one you picked on the main menu.
    public static int Chosen
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt("Character", 0), 0, Names.Length - 1);
        set => PlayerPrefs.SetInt("Character", (value % Names.Length + Names.Length) % Names.Length);
    }

    void Awake()
    {
        move = GetComponent<PlayerMove>();
        health = GetComponent<PlayerHealth>();
        planks = GetComponent<PlankBag>();
        gun = GetComponent<Gun>();
    }

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        character.OnValueChanged += OnCharacterChanged;
        lastPosition = transform.position;
        lastHealth = health.Current;
        if (CrewRoom.Instance == null)
        {
            if (IsOwner) ChooseRpc(Chosen);
        }
        else if (IsServer) character.Value = Mathf.Max(0, CrewRoom.Instance.CharacterOf(OwnerClientId));
        if (IsOwner && character.Value >= 0) Chosen = character.Value;      // next time you start as the same one
        Dress();
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        character.OnValueChanged -= OnCharacterChanged;
    }

    // No two people are the same character. If yours is taken, you get the next one.
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void ChooseRpc(int wanted)
    {
        for (int i = 0; i < Names.Length; i++)
        {
            int option = (Mathf.Abs(wanted) + i) % Names.Length;
            if (All.Exists(c => c != this && c.character.Value == option)) continue;
            character.Value = option;
            return;
        }
    }

    void OnCharacterChanged(int before, int now) => Dress();

    void Dress()
    {
        if (character.Value < 0) return;
        looks.Wear(character.Value);
        if (IsOwner) looks.OnlyShadow();
    }

    // Gun calls these on every machine.
    public void Fire()
    {
        kick = 1f;
        slideBack = 1f;
        if (!IsOwner) pistol.Fire(transform.TransformVector(speed));
    }

    public void Reload(float seconds)
    {
        reloadAt = Time.time;
        reloadTime = seconds;
    }

    // PlayerHealth calls this when you go down, get up or die.
    public void Fall() => settleUntil = Time.time + 0.7f;

    void LateUpdate()
    {
        if (!IsSpawned) return;
        if (IsOwner) Tell();
        if (looks.Look < 0) return;

        Measure();
        Doing now = (Doing)doing.Value;
        float quick = BodyRig.Ease(10f);
        pitch = Mathf.Lerp(pitch, aim.Value, BodyRig.Ease(18f));
        sprint = Mathf.Lerp(sprint, (now & Doing.Sprinting) != 0 ? 1f : 0f, quick);
        slide = Mathf.Lerp(slide, (now & Doing.Sliding) != 0 ? 1f : 0f, BodyRig.Ease(14f));
        kneel = Mathf.Lerp(kneel, (now & Doing.Helping) != 0 ? 1f : 0f, quick);
        reach = Mathf.Lerp(reach, (now & (Doing.Carrying | Doing.Helping | Doing.Working)) != 0 ? 1f : 0f, quick);
        limp = Mathf.Lerp(limp, health.Limp, quick);
        kick = Mathf.MoveTowards(kick, 0f, 7f * Time.deltaTime);
        slideBack = Mathf.MoveTowards(slideBack, 0f, 14f * Time.deltaTime);

        bool floored = (now & Doing.Floored) != 0;
        if (floored != wasFloored) settleUntil = Time.time + 0.5f;
        wasFloored = floored;

        if (health.IsDead || floored && health.IsUp) looks.Rig.LieDead();
        else if (health.IsDown) looks.Rig.Crawl(phase, Mathf.Clamp01(speed.magnitude / 0.5f), 0f);
        else Stand((now & Doing.Working) != 0);

        bool settling = Time.time < settleUntil;
        looks.Rig.Apply(looks.Bones, BodyRig.Ease(settling ? floored ? 14f : 8f : follow));
        ShowPistol();
    }

    // Your own machine tells the others. It only sends when something changes.
    void Tell()
    {
        sbyte angle = (sbyte)Mathf.RoundToInt(Mathf.Clamp(move.Pitch, -85f, 85f));
        if (Mathf.Abs(angle - aim.Value) >= 2) aim.Value = angle;

        Doing now = Doing.Nothing;
        if (move.Sprinting && move.Velocity.magnitude > 4f) now |= Doing.Sprinting;
        if (move.Sliding) now |= Doing.Sliding;
        if (move.IsCarrying) now |= Doing.Carrying;
        if (ReviveHands.Busy && health.IsUp) now |= Doing.Helping;
        if (GasRun.HandsBusy || planks != null && planks.Busy) now |= Doing.Working;
        if (move.KnockedDown) now |= Doing.Floored;
        if ((byte)now != doing.Value) doing.Value = (byte)now;
    }

    void Measure()
    {
        Vector3 moved = transform.position - lastPosition;
        lastPosition = transform.position;
        moved.y = 0f;
        if (moved.magnitude > 2f) moved = Vector3.zero;     // moved by the game, not by walking
        speed = Vector3.Lerp(speed, transform.InverseTransformDirection(moved) / Mathf.Max(Time.deltaTime, 0.001f), BodyRig.Ease(10f));

        float fast = speed.magnitude;
        float cycle = health.IsUp ? Stride(fast) / Planted(fast) : 0.72f;
        phase = Mathf.Repeat(phase + moved.magnitude / Mathf.Max(cycle, 0.2f), 1f);

        // A hit throws the shoulders back for a moment.
        if (health.Current < lastHealth) flinchSpeed += new Vector3(-240f, Random.Range(-160f, 160f), Random.Range(-160f, 160f));
        lastHealth = health.Current;
        float dt = Mathf.Min(Time.deltaTime, 0.03f);
        flinchSpeed += (-150f * flinch - 14f * flinchSpeed) * dt;
        flinch += flinchSpeed * dt;
    }

    static float Moving(float fast) => Mathf.Clamp01(fast / 1.4f);
    static float Running(float fast) => Mathf.Clamp01((fast - 2.4f) / 3f);
    static float Stride(float fast) => Mathf.Lerp(0.55f, 1.35f, fast / 6.5f) * Moving(fast);
    static float Planted(float fast) => Mathf.Lerp(0.62f, 0.4f, Running(fast));

    void Stand(bool working)
    {
        BodyRig rig = looks.Rig;
        float fast = speed.magnitude;
        float go = Moving(fast);
        float run = Running(fast);
        Vector3 way = fast > 0.05f ? speed / fast : Vector3.forward;
        float breath = Mathf.Sin(Time.time * 1.7f + OwnerClientId);
        float jitter = character.Value < Restless.Length ? Restless[character.Value] * (1f - go) : 0f;
        float itch = jitter * (Mathf.PerlinNoise(Time.time * 7f, 1.7f) - 0.5f);
        float glance = jitter * Mathf.Round(Mathf.PerlinNoise(Time.time * 0.9f, 5.3f) * 4f - 2f) * 14f;      // looks around in quick jumps
        breath *= 1f + jitter * 1.5f;
        float swing = BodyRig.Wave(phase);
        float badStep = limp * Mathf.Max(0f, swing) * go;

        // Hips. They twist toward the way you walk, while the chest keeps facing your aim.
        float bob = (Mathf.Abs(BodyRig.Wave(phase + 0.25f)) * Mathf.Lerp(0.03f, 0.06f, run) - Mathf.Lerp(0.03f, 0.05f, run)) * go;
        float twist = Mathf.Clamp(way.x * (way.z < -0.3f ? -1f : 1f) * 38f, -50f, 50f) * go;
        Vector3 hips = new Vector3(swing * 0.022f * go, 0.895f - 0.03f * run + bob + breath * 0.004f - badStep * 0.07f, 0f);
        hips = Vector3.Lerp(hips, new Vector3(0f, 0.3f, -0.12f), slide);
        hips = Vector3.Lerp(hips, new Vector3(0f, 0.52f, -0.05f), kneel);
        rig.Hips(hips, Quaternion.Slerp(Quaternion.Euler(0f, twist, swing * -3f * go), Quaternion.Euler(-24f, 18f, 0f), slide));

        float lean = Mathf.Lerp(3f, 14f, run) * go * way.z + sprint * 7f + badStep * 10f;
        rig.Set(Bone.Torso, Quaternion.Euler(
            Mathf.Lerp(lean + pitch * 0.35f + (1f - go) * 1.5f, -4f + pitch * 0.3f, slide) + breath * 0.8f + kneel * 24f,
            Mathf.Lerp(-6f, 0f, sprint) + swing * Mathf.Lerp(4f, 9f, run) * go, swing * 2f * go + badStep * 8f) * Quaternion.Euler(flinch));
        rig.Set(Bone.Head, Quaternion.Euler(pitch * 0.85f + sprint * 3f + itch * 14f, glance + itch * 10f, -swing * go + itch * 16f) * Quaternion.Euler(flinch * 0.6f));
        rig.SetFromParent(Bone.Jaw, Quaternion.identity);

        for (int side = -1; side <= 1; side += 2)
        {
            BodyRig.Step step = BodyRig.StepAt(phase + (side < 0 ? 0f : 0.5f), Stride(fast), Planted(fast), Mathf.Lerp(0.09f, 0.2f, run) * go);
            float width = 0.1f + 0.03f * (1f - go);
            Vector3 foot = new Vector3(side * width * (1f - 0.25f * run) + way.x * step.Along, BodyRig.Ankle + step.Up,
                way.z * step.Along + (1f - go) * (side < 0 ? 0.13f : -0.12f) - 0.02f);
            foot = Vector3.Lerp(foot, side < 0 ? new Vector3(-0.12f, 0.12f, 0.68f) : new Vector3(0.13f, 0.09f, 0.22f), slide);
            foot = Vector3.Lerp(foot, side < 0 ? new Vector3(-0.14f, 0.07f, 0.3f) : new Vector3(0.12f, 0.1f, -0.42f), kneel);
            float tip = Mathf.Lerp(step.Tip * go * way.z, side < 0 ? -38f : 10f, slide);
            if (side > 0) tip = Mathf.Lerp(tip, 62f, kneel);
            rig.Leg(side < 0 ? Bone.LegL : Bone.LegR, foot, rig.Turn(Bone.Hips) * new Vector3(side * 0.22f, 0f, 1f),
                Quaternion.Euler(tip, twist * 0.6f + (1f - go) * (side < 0 ? -6f : 28f), 0f));
        }

        Arms(rig, swing, working);
    }

    void Arms(BodyRig rig, float swing, bool working)
    {
        Quaternion chest = rig.Turn(Bone.Torso);
        Quaternion look = Quaternion.Euler(pitch, 0f, 0f);
        Vector3 shoulders = rig.At(Bone.Torso) + chest * new Vector3(0f, 0.47f, 0f);

        // The gun first: held out in front, in line with the eyes. The hands follow it.
        Quaternion hold = look * Quaternion.Euler(-kick * 16f, 0f, 0f);
        Vector3 wrist = shoulders + look * new Vector3(0.055f, 0.1f + kick * 0.03f, 0.43f - kick * 0.06f);
        Vector3 low = rig.At(Bone.Torso) + chest * new Vector3(0.13f + 0.02f * swing, 0.24f + 0.02f * Mathf.Abs(swing), 0.27f + 0.03f * swing);
        hold = Quaternion.Slerp(hold, chest * Quaternion.Euler(38f, -58f, 0f), sprint);
        wrist = Vector3.Lerp(wrist, low, sprint);

        float reload = Mathf.Clamp01((Time.time - reloadAt) / reloadTime);
        float tilt = reload < 1f ? Mathf.Sqrt(Mathf.Sin(reload * Mathf.PI)) : 0f;
        hold *= Quaternion.Euler(-24f * tilt, 18f * tilt, -26f * tilt);
        wrist += new Vector3(-0.02f, -0.09f, -0.13f) * tilt;

        Vector3 left = wrist + hold * new Vector3(-0.075f, -0.028f, -0.012f);
        Quaternion leftHand = hold * Quaternion.Euler(0f, 38f, 0f) * Quaternion.Euler(-90f, 0f, 0f);
        if (reload < 1f)
        {
            // Pull the magazine, get another from the belt, push it in.
            Vector3 magazine = wrist + hold * new Vector3(-0.03f, -0.17f, -0.02f);
            Vector3 belt = rig.At(Bone.Hips) + chest * new Vector3(-0.17f, 0.05f, 0.12f);
            left = reload < 0.12f ? Vector3.Lerp(left, magazine, BodyRig.Smooth(reload / 0.12f))
                : reload < 0.38f ? Vector3.Lerp(magazine, belt, BodyRig.Smooth((reload - 0.12f) / 0.26f))
                : reload < 0.68f ? Vector3.Lerp(belt, magazine, BodyRig.Smooth((reload - 0.38f) / 0.3f))
                : Vector3.Lerp(magazine, left, BodyRig.Smooth((reload - 0.74f) / 0.26f));
            leftHand = Quaternion.Slerp(leftHand, hold * Quaternion.Euler(0f, 20f, 0f) * Quaternion.Euler(-120f, 0f, 0f), tilt);
        }
        Quaternion rightHand = hold * Quaternion.Euler(-90f, 0f, 0f);

        // Or both hands on something else.
        if (reach > 0.01f)
        {
            float work = working || kneel > 0.5f ? Mathf.Sin(Time.time * 9f) * 0.05f : 0f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 grab = shoulders + look * new Vector3(side * 0.18f, -0.1f + work * side, 0.46f);
                grab = Vector3.Lerp(grab, shoulders + chest * new Vector3(side * 0.1f, -0.26f + work * side, 0.4f), kneel);
                Quaternion palm = look * Quaternion.Euler(-90f, 0f, 0f) * Quaternion.Euler(0f, side * -70f, 0f);
                if (side < 0)
                {
                    left = Vector3.Lerp(left, grab, reach);
                    leftHand = Quaternion.Slerp(leftHand, palm, reach);
                }
                else
                {
                    wrist = Vector3.Lerp(wrist, grab, reach);
                    rightHand = Quaternion.Slerp(rightHand, palm, reach);
                }
            }
        }

        rig.Arm(Bone.ArmR, wrist, chest * new Vector3(-0.45f, 1f, 0.1f), rightHand);
        rig.Arm(Bone.ArmL, left, chest * new Vector3(0.4f, 1f, 0.1f), leftHand);
    }

    void ShowPistol()
    {
        bool holding = health.IsUp && !wasFloored && reach < 0.5f;
        if (pistol.gameObject.activeSelf != holding) pistol.gameObject.SetActive(holding);
        float reload = (Time.time - reloadAt) / reloadTime;
        pistol.Pose(slideBack, reload < 0.12f || reload > 0.52f);
        if (!IsOwner) gun.MuzzleIsAt(pistol.transform.TransformPoint(PistolModel.Muzzle));
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetList() => All.Clear();
}

using UnityEngine;

// How a zombie moves. Each one gets its own bad posture, dragging leg and stiff arm,
// picked from its network ID so it looks the same on every screen. Runners sprint, Bloaters
// waddle and Howlers scream. Shots push the part they hit.
public class ZombieAnimator : MonoBehaviour
{
    [SerializeField] float follow = 22f;            // lower is smoother
    [SerializeField] float hitStrength = 1f;        // how far shots throw them around

    Zombie zombie;
    BodyLooks looks;
    Vector3 lastPosition;
    float speed;
    float phase;
    float clock;
    float near;
    float nextLookAt;
    bool playerNear;
    float swingAt = -10f;
    float swingTime = 0.9f;
    float screamAt = -10f;
    float screamTime = 1f;
    float scream;                           // 0 to 1
    float buckle;                           // a leg giving way
    float crawl;                            // seconds since it lost a leg
    float climb;
    float dripIn = 1f;
    Vector3 body, bodySpeed;                // degrees, springs back
    Vector3 skull, skullSpeed;
    readonly float[] armHit = new float[2];
    readonly Vector3[] armPush = new Vector3[2];

    // This one's own way of being wrong
    float hunch, tilt, twist, lean, drag, armL, armR, side, jaw;
    float wide;             // how far apart the feet are
    float waddle = 1f;      // how much it rocks from side to side
    float twitch;
    bool runs;

    public void Begin(Zombie owner, BodyLooks its, ulong id)
    {
        zombie = owner;
        looks = its;
        System.Random dice = new System.Random((int)(id * 7919 % int.MaxValue));
        hunch = Range(dice, 14f, 38f);
        tilt = Range(dice, -28f, 28f);
        twist = Range(dice, -14f, 14f);
        lean = Range(dice, -8f, 8f);
        drag = dice.Next(3) == 0 ? 0f : Range(dice, 0.3f, 1f);
        armL = Range(dice, 0f, 1f);
        armR = Range(dice, 0f, 1f);
        side = dice.Next(2) == 0 ? -1f : 1f;
        jaw = Range(dice, 0f, 16f);
        clock = Range(dice, 0f, 60f);
        phase = Range(dice, 0f, 1f);
        switch (owner.Type)
        {
            case ZombieType.Runner:
                runs = true;
                hunch = Range(dice, 28f, 44f);
                drag = 0f;
                armL = armR = 0.1f;
                break;
            case ZombieType.Bloater:
                hunch = Range(dice, -12f, -4f);      // leans back to carry the belly
                tilt *= 0.5f;
                drag = 0f;
                armL = armR = 0.12f;
                wide = 0.09f;
                waddle = 2.1f;
                break;
            case ZombieType.Howler:
                hunch = Range(dice, 4f, 12f);
                armL = armR = 0f;
                drag = 0f;
                twitch = 1f;
                break;
        }
        lastPosition = transform.position;
        Pose();
        looks.Rig.Apply(looks.Bones, 1f);
    }

    static float Range(System.Random dice, float from, float to) => Mathf.Lerp(from, to, (float)dice.NextDouble());

    // It lands a third of the way through.
    public void Swing(float windUp)
    {
        swingAt = Time.time;
        swingTime = windUp / 0.355f;
    }

    public void Scream(float seconds)
    {
        screamAt = Time.time;
        screamTime = seconds;
    }

    public void StopScream() => screamAt = -10f;

    // point and direction are in the world. force 1 is a pistol shot.
    public void Hit(Bone part, Vector3 point, Vector3 direction, float force)
    {
        if (looks == null) return;
        force *= hitStrength;
        Vector3 push = transform.InverseTransformDirection(direction);

        // Pushing something above its joint tips it over. Pushing one side of it turns it.
        Vector3 fromHips = transform.InverseTransformPoint(point) - transform.InverseTransformPoint(looks.Bones[(int)Bone.Hips].position);
        Vector3 torque = Vector3.Cross(new Vector3(fromHips.x * 3f, Mathf.Max(0.15f, fromHips.y), 0f), push);

        switch (part)
        {
            case Bone.Head: case Bone.Jaw:
                skullSpeed += Vector3.Cross(Vector3.up, push) * (900f * force) + Vector3.up * (Random.Range(-300f, 300f) * force);
                bodySpeed += torque * (220f * force);
                break;
            case Bone.ArmL: case Bone.ForeL: case Bone.HandL: Arm(0, push, force); break;
            case Bone.ArmR: case Bone.ForeR: case Bone.HandR: Arm(1, push, force); break;
            case Bone.Torso: case Bone.Hips:
                bodySpeed += torque * (950f * force);
                skullSpeed -= Vector3.Cross(Vector3.up, push) * (260f * force);      // the head lags behind
                break;
            default:
                buckle = 1f;
                bodySpeed += new Vector3(180f, 0f, (int)part < (int)Bone.LegR ? 160f : -160f) * force;
                break;
        }
    }

    void Arm(int which, Vector3 push, float force)
    {
        armHit[which] = 1f;
        armPush[which] = push * (0.32f * force) + Vector3.down * 0.1f;
        bodySpeed += Vector3.Cross(new Vector3(which == 0 ? -0.6f : 0.6f, 0.2f, 0f), push) * (520f * force);      // that shoulder goes with it
    }

    void LateUpdate()
    {
        if (looks == null || looks.Look < 0) return;
        float dt = Mathf.Min(Time.deltaTime, 0.03f);
        clock += Time.deltaTime;

        Vector3 moved = transform.position - lastPosition;
        lastPosition = transform.position;
        moved.y = 0f;
        float distance = moved.magnitude < 2f ? moved.magnitude : 0f;
        distance /= zombie.Size;        // bigger legs take bigger steps
        speed = Mathf.Lerp(speed, distance / Mathf.Max(Time.deltaTime, 0.001f), BodyRig.Ease(8f));
        float cycle = Crawling ? 0.72f : Stride / Planted;
        phase = Mathf.Repeat(phase + distance / Mathf.Max(cycle, 0.25f), 1f);

        // They reach for you when you're close.
        if (Time.time >= nextLookAt)
        {
            nextLookAt = Time.time + 0.25f;
            playerNear = false;
            foreach (PlayerHealth player in PlayerHealth.All)
                if (player.IsUp && (player.transform.position - transform.position).sqrMagnitude < 16f) playerNear = true;
        }
        near = Mathf.MoveTowards(near, playerNear ? 1f : 0f, 1.8f * Time.deltaTime);
        climb = Mathf.MoveTowards(climb, zombie.Climbing ? 1f : 0f, 5f * Time.deltaTime);
        scream = Mathf.MoveTowards(scream, Time.time < screamAt + screamTime ? 1f : 0f, 5f * Time.deltaTime);
        crawl = Crawling ? crawl + Time.deltaTime : 0f;

        Spring(ref body, ref bodySpeed, 120f, 11f, dt);
        Spring(ref skull, ref skullSpeed, 170f, 12f, dt);
        buckle = Mathf.MoveTowards(buckle, 0f, 1.7f * Time.deltaTime);
        for (int i = 0; i < 2; i++) armHit[i] = Mathf.MoveTowards(armHit[i], 0f, 1.6f * Time.deltaTime);

        if (Crawling) looks.Rig.Crawl(phase, Mathf.Clamp01(speed / 0.5f), tilt * 0.6f);
        else Pose();
        looks.Rig.Apply(looks.Bones, BodyRig.Ease(Crawling && crawl < 0.8f ? 5f : follow));

        // Blood on the floor behind anything that's missing a piece.
        if (looks.Missing == BodyLooks.Lost.None) return;
        dripIn -= distance;
        if (dripIn > 0f) return;
        dripIn = Random.Range(0.35f, 1f);
        Effects.Drip(looks.Bones[(int)Bone.Hips].position);
    }

    bool Crawling => (looks.Missing & (BodyLooks.Lost.LegL | BodyLooks.Lost.LegR)) != 0;
    float Moving => Mathf.Clamp01(speed / 0.7f);
    float Fast => Mathf.Clamp01((speed - 2.2f) / 2.4f);     // anything quick enough breaks into a run
    float Stride => (Mathf.Lerp(0.3f, 0.78f, speed / 2f) + 0.42f * Fast) * Moving * (wide > 0f ? 0.72f : 1f);
    float Planted => Mathf.Lerp(0.62f, 0.4f, Fast);

    static void Spring(ref Vector3 value, ref Vector3 change, float stiffness, float damping, float dt)
    {
        change += (-stiffness * value - damping * change) * dt;
        value = Vector3.ClampMagnitude(value + change * dt, 65f);
    }

    void Pose()
    {
        BodyRig rig = looks.Rig;
        float go = Moving;
        float swing = BodyRig.Wave(phase);

        // An attack: haul back, claw down, recover.
        float a = Mathf.Clamp01((Time.time - swingAt) / swingTime);
        float wind = a >= 1f ? 0f : a < 0.35f ? BodyRig.Smooth(a / 0.35f) : 1f - BodyRig.Smooth((a - 0.35f) / 0.12f);
        float strike = a >= 1f || a < 0.35f ? 0f : a < 0.5f ? BodyRig.Smooth((a - 0.35f) / 0.12f) : 1f - BodyRig.Smooth((a - 0.55f) / 0.45f);

        Quaternion hurt = Quaternion.Euler(body);
        Quaternion hurtHead = Quaternion.Euler(skull);
        float give = BodyRig.Smooth(buckle);

        // Running throws the body forward and the arms out behind it. Screaming does the opposite.
        float fast = Fast * (1f - wind) * (1f - strike);
        float bend = hunch * Mathf.Lerp(1f, runs ? 1.1f : 1.25f, fast);
        float shiver = twitch * (Mathf.PerlinNoise(clock * 9f, 3.1f) - 0.5f) * (Mathf.PerlinNoise(clock * 0.7f, 8.3f) > 0.55f ? 26f : 5f);
        float shake = scream * Mathf.Sin(clock * 47f);

        rig.Hips(new Vector3(swing * 0.045f * go * waddle,
                0.845f + 0.02f * Mathf.Abs(BodyRig.Wave(phase + 0.25f)) * go - 0.05f * drag * Mathf.Max(0f, swing) * go - give * 0.2f - strike * 0.05f,
                strike * 0.1f - wind * 0.05f - scream * 0.04f),
            Quaternion.Euler(6f, swing * 9f * go, swing * -7f * go * waddle - drag * 4f) * Quaternion.Slerp(Quaternion.identity, hurt, 0.4f));
        rig.Set(Bone.Torso, hurt * Quaternion.Euler(
            bend * 0.75f - wind * 20f + strike * 24f + give * 16f + climb * 22f - scream * 26f + shake + 3f * BodyRig.Wave(phase * 2f) * go,
            swing * -13f * go + twist - strike * 8f * side + shiver * 0.4f,
            swing * 8f * go * waddle + lean));
        rig.Set(Bone.Head, hurt * hurtHead * Quaternion.Euler(
            hunch * 0.15f - 14f * fast - 34f * scream + shake * 2f - 8f * near - wind * 18f + strike * 6f + 4f * Mathf.Sin(clock * 1.7f),
            twist * 0.4f + 7f * Mathf.Sin(clock * 0.9f + 1f) + shiver,
            shiver * 0.8f + tilt * (1f - scream) * (1f - 0.5f * near) + swing * -6f * go + 4f * Mathf.Sin(clock * 1.3f)));
        rig.SetFromParent(Bone.Jaw, Quaternion.Euler(4f + jaw + 8f * near + wind * 14f + strike * 20f + scream * 44f + 5f * Mathf.Sin(clock * 2.3f), 0f, 3f * Mathf.Sin(clock * 1.1f)));

        for (int s = -1; s <= 1; s += 2)
        {
            float bad = s > 0 ? drag : 0f;      // the right leg is the one that drags
            BodyRig.Step step = BodyRig.StepAt(phase + (s < 0 ? 0f : 0.5f), Stride * (1f - 0.35f * bad), Planted + 0.1f * bad, (Mathf.Lerp(0.1f, 0.015f, bad) + 0.13f * Fast) * go);
            Vector3 foot = new Vector3(s * (0.11f + 0.03f * bad + wide - 0.03f * Fast), BodyRig.Ankle + step.Up + climb * 0.35f * Mathf.Max(0f, Mathf.Sin(clock * 7f + s * 1.6f)),
                step.Along - 0.03f - 0.1f * bad * go + (1f - go) * (s < 0 ? 0.09f : -0.09f));
            float tip = (step.Tip * (1f - 0.4f * bad) + 26f * bad * Mathf.Max(0f, -step.Along)) * go;
            rig.Leg(s < 0 ? Bone.LegL : Bone.LegR, foot, rig.Turn(Bone.Hips) * new Vector3(s * (0.15f + 0.35f * bad + wide * 3f), 0f, 1f),
                Quaternion.Euler(tip, s * (10f + 26f * bad), 0f));
        }

        for (int s = -1; s <= 1; s += 2)
        {
            int which = s < 0 ? 0 : 1;
            Bone arm = s < 0 ? Bone.ArmL : Bone.ArmR;
            float limpArm = BodyRig.Smooth(armHit[which]);
            float up = BodyRig.Smooth(Mathf.Clamp01((s < 0 ? armL : armR) + Mathf.Max(near * 0.7f, climb)) * (1f - limpArm));
            float shake1 = Mathf.Sin(clock * 1.9f + s * 1.3f + (int)arm);
            float shake2 = Mathf.Sin(clock * 1.4f + (int)arm * 2f);

            // Hanging, reaching, hauled back, clawing down.
            Vector3 shoulder = rig.Joint(arm);
            Vector3 hanging = new Vector3(s * 0.07f + 0.015f * shake1, -0.5f, 0.05f + swing * s * -0.09f * go + 0.02f * shake2);
            Vector3 reaching = new Vector3(s * -0.03f + 0.05f * shake1, Mathf.Lerp(-0.12f, 0f, near) + 0.05f * shake2 + swing * s * 0.03f, 0.47f);
            hanging.x += s * wide * 2.6f;        // around the belly
            reaching.x += s * wide * 1.6f;
            Vector3 hand = Vector3.Lerp(hanging, reaching, up);
            hand = Vector3.Lerp(hand, new Vector3(s * 0.16f, -0.36f - 0.05f * shake1, -0.26f + swing * s * -0.16f), fast * (runs ? 1f - near * 0.6f : 0.5f));
            hand = Vector3.Lerp(hand, new Vector3(s * 0.4f, -0.3f + 0.02f * shake, -0.12f), scream);
            hand = Vector3.Lerp(hand, new Vector3(s * 0.17f, 0.3f, 0.06f), wind);
            hand = Vector3.Lerp(hand, new Vector3(-s * 0.13f, -0.26f, 0.42f), strike);
            hand += armPush[which] * limpArm;

            Quaternion loose = Quaternion.Euler(-12f + 8f * shake1, s * -40f, s * 4f);
            Quaternion open = Quaternion.Euler(-86f + 14f * shake2 - 60f * wind + 60f * strike, s * (-10f + 10f * shake1), s * -30f);
            rig.Arm(arm, shoulder + hand, new Vector3(-s * Mathf.Lerp(0.15f, 0.75f, up), Mathf.Lerp(0.1f, 1f, up), Mathf.Lerp(1f, 0.25f, up)),
                Quaternion.Slerp(loose, open, Mathf.Clamp01(up * (1f - fast * 0.7f) + wind + strike)));
        }
    }
}

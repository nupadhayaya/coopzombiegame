using UnityEngine;

public enum Bone
{
    Hips, Torso, Head, Jaw,
    ArmL, ForeL, HandL, ArmR, ForeR, HandR,
    LegL, ShinL, FootL, LegR, ShinR, FootR
}

// Poses a body with maths instead of animation files. You say where the hands and feet
// go, and the elbows and knees work themselves out. Everything is measured from the
// ground between the feet, looking along +z.
public class BodyRig
{
    public const int Bones = 16;
    public const float Ankle = 0.07f;       // how high the ankle is when the foot is flat

    const float UpperArm = 0.29f, LowerArm = 0.245f, Thigh = 0.43f, Shin = 0.4f;

    static readonly int[] Parents = { -1, 0, 1, 2, 1, 4, 5, 1, 7, 8, 0, 10, 11, 0, 13, 14 };

    // Where each joint sits on the one before it. The models are cut to match.
    static readonly Vector3[] Rest =
    {
        new Vector3(0f, 0.93f, 0f), Vector3.zero, new Vector3(0f, 0.57f, 0f), new Vector3(0f, 0.075f, -0.01f),
        new Vector3(-0.2f, 0.47f, 0f), new Vector3(0f, -UpperArm, 0f), new Vector3(0f, -LowerArm, 0f),
        new Vector3(0.2f, 0.47f, 0f), new Vector3(0f, -UpperArm, 0f), new Vector3(0f, -LowerArm, 0f),
        new Vector3(-0.09f, -0.03f, 0f), new Vector3(0f, -Thigh, 0f), new Vector3(0f, -Shin, 0f),
        new Vector3(0.09f, -0.03f, 0f), new Vector3(0f, -Thigh, 0f), new Vector3(0f, -Shin, 0f)
    };

    readonly Vector3[] at = new Vector3[Bones];
    readonly Quaternion[] turn = new Quaternion[Bones];

    public static int ParentOf(int bone) => Parents[bone];
    public static Vector3 RestOf(int bone) => Rest[bone];

    public BodyRig()
    {
        for (int i = 0; i < Bones; i++) turn[i] = Quaternion.identity;
    }

    public Vector3 At(Bone bone) => at[(int)bone];
    public Quaternion Turn(Bone bone) => turn[(int)bone];

    // Where a joint is, worked out from its parent, before the bone itself is posed.
    public Vector3 Joint(Bone bone)
    {
        int parent = Parents[(int)bone];
        return at[parent] + turn[parent] * Rest[(int)bone];
    }

    public void Hips(Vector3 place, Quaternion rotation)
    {
        at[0] = place;
        turn[0] = rotation;
    }

    public void Set(Bone bone, Quaternion rotation)
    {
        at[(int)bone] = Joint(bone);
        turn[(int)bone] = rotation;
    }

    public void SetFromParent(Bone bone, Quaternion rotation) => Set(bone, turn[Parents[(int)bone]] * rotation);

    // front is where the knee points.
    public void Leg(Bone thigh, Vector3 ankle, Vector3 front, Quaternion foot)
    {
        Reach(thigh, ankle, front, Thigh, Shin, 1f);
        Set(thigh + 2, foot);
    }

    // inside is where the crook of the elbow faces. The elbow itself goes the other way.
    public void Arm(Bone upper, Vector3 wrist, Vector3 inside, Quaternion hand)
    {
        Reach(upper, wrist, inside, UpperArm, LowerArm, -1f);
        Set(upper + 2, hand);
    }

    void Reach(Bone first, Vector3 target, Vector3 front, float length1, float length2, float bend)
    {
        Vector3 from = Joint(first);
        Vector3 along = target - from;
        float distance = Mathf.Clamp(along.magnitude, Mathf.Abs(length1 - length2) + 0.01f, length1 + length2 - 0.004f);
        along = along.sqrMagnitude > 0.000001f ? along.normalized : Vector3.down;

        front = Vector3.ProjectOnPlane(front, along).normalized;
        float cos = Mathf.Clamp((length1 * length1 + distance * distance - length2 * length2) / (2f * length1 * distance), -1f, 1f);
        float sin = Mathf.Sqrt(1f - cos * cos);
        Vector3 middle = from + along * (length1 * cos) + front * (length1 * sin * bend);
        Set(first, Hang((middle - from).normalized, front));
        Set(first + 1, Hang((from + along * distance - middle).normalized, front));
    }

    // Limbs are modelled hanging straight down.
    static Quaternion Hang(Vector3 along, Vector3 front)
    {
        Vector3 flat = Vector3.ProjectOnPlane(front, along);
        return flat.sqrMagnitude < 0.00001f ? Quaternion.FromToRotation(Vector3.down, along) : Quaternion.LookRotation(flat, -along);
    }

    // follow is 1 to snap to the pose, or less to ease into it.
    public void Apply(Transform[] bones, float follow)
    {
        bones[0].localPosition = Vector3.Lerp(bones[0].localPosition, at[0], follow);
        bones[0].localRotation = Quaternion.Slerp(bones[0].localRotation, turn[0], follow);
        for (int i = 1; i < Bones; i++)
            bones[i].localRotation = Quaternion.Slerp(bones[i].localRotation, Quaternion.Inverse(turn[Parents[i]]) * turn[i], follow);
    }

    // ---- Shared poses ----

    public struct Step
    {
        public float Along;     // in front of the hip, or behind it
        public float Up;
        public float Tip;       // degrees, heel first and then toes
    }

    // One foot of a walk or a run. It stays planted while the body passes over it, then swings through.
    public static Step StepAt(float phase, float stride, float planted, float lift)
    {
        phase = Mathf.Repeat(phase, 1f);
        float size = Mathf.Min(1f, stride);
        Step step;
        if (phase < planted)
        {
            float t = phase / planted;
            step.Along = Mathf.Lerp(0.5f, -0.5f, t) * stride;
            step.Up = t > 0.7f ? (t - 0.7f) * 0.16f * size : 0f;
            step.Tip = t < 0.15f ? -14f * (1f - t / 0.15f) : t > 0.6f ? 34f * (t - 0.6f) / 0.4f : 0f;
        }
        else
        {
            float t = (phase - planted) / (1f - planted);
            step.Along = Mathf.Lerp(-0.5f, 0.5f, Smooth(t)) * stride;
            step.Up = 0.045f * (1f - t) * size + Mathf.Sin(t * Mathf.PI) * lift;
            step.Tip = Mathf.Lerp(34f, -14f, Smooth(t)) + 14f * Mathf.Sin(t * Mathf.PI);
        }
        return step;
    }

    // On the belly, dragging along with the arms. phase goes up by one for each full pull.
    public void Crawl(float phase, float moving, float headTilt)
    {
        float swing = Wave(phase);
        Hips(new Vector3(0f, 0.15f, -0.55f), Quaternion.Euler(84f, swing * 7f * moving, swing * 5f * moving));
        Set(Bone.Torso, Quaternion.Euler(66f, swing * -9f * moving, swing * -7f));
        Set(Bone.Head, Quaternion.Euler(-6f + 8f * Wave(phase * 2f) * moving, swing * 8f, headTilt));
        SetFromParent(Bone.Jaw, Quaternion.Euler(16f, 0f, 0f));

        for (int side = -1; side <= 1; side += 2)
        {
            Bone arm = side < 0 ? Bone.ArmL : Bone.ArmR;
            Vector3 shoulder = Joint(arm);
            float t = Mathf.Repeat(phase + (side < 0 ? 0f : 0.5f), 1f);
            bool pulling = t < 0.6f;
            float ahead = pulling ? Mathf.Lerp(0.44f, 0.08f, t / 0.6f) : Mathf.Lerp(0.08f, 0.44f, Smooth((t - 0.6f) / 0.4f));
            float height = pulling ? 0.05f : 0.05f + 0.13f * Mathf.Sin((t - 0.6f) / 0.4f * Mathf.PI);
            Arm(arm, new Vector3(shoulder.x + side * 0.06f, height, shoulder.z + Mathf.Lerp(0.3f, ahead, moving)),
                new Vector3(-side * 0.9f, -0.25f, 0.3f), Quaternion.Euler(-78f, side * -8f, 0f));

            Bone leg = side < 0 ? Bone.LegL : Bone.LegR;
            float push = moving * (Wave(phase + (side < 0 ? 0.5f : 0f)) * 0.5f + 0.5f);
            Leg(leg, new Vector3(side * (0.13f + 0.16f * push), 0.09f, Joint(leg).z - 0.8f + 0.32f * push),
                new Vector3(side * 0.75f, -0.4f, 0.1f), Quaternion.Euler(78f, side * 25f, 0f));
        }
    }

    // Flat on the back.
    public void LieDead()
    {
        Hips(new Vector3(0f, 0.12f, 0.1f), Quaternion.Euler(-88f, 0f, 0f));
        Set(Bone.Torso, Quaternion.Euler(-86f, 0f, 4f));
        Set(Bone.Head, Quaternion.Euler(-80f, 0f, 0f) * Quaternion.Euler(0f, 34f, 12f));
        SetFromParent(Bone.Jaw, Quaternion.Euler(12f, 0f, 0f));
        Arm(Bone.ArmL, Joint(Bone.ArmL) + new Vector3(-0.36f, -0.05f, 0.18f), Vector3.up, Quaternion.Euler(0f, 60f, -90f));
        Arm(Bone.ArmR, Joint(Bone.ArmR) + new Vector3(0.24f, -0.05f, -0.3f), Vector3.up, Quaternion.Euler(0f, -40f, 90f));
        Leg(Bone.LegL, Joint(Bone.LegL) + new Vector3(-0.14f, -0.05f, 0.79f), new Vector3(-0.4f, 1f, 0f), Quaternion.Euler(-70f, -30f, 0f));
        Leg(Bone.LegR, Joint(Bone.LegR) + new Vector3(0.24f, -0.03f, 0.66f), new Vector3(0.7f, 1f, 0f), Quaternion.Euler(-65f, 40f, 0f));
    }

    public static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    // A sine wave that repeats every 1.
    public static float Wave(float turns) => Mathf.Sin(turns * Mathf.PI * 2f);

    // How much of the way to go this frame, the same at any frame rate.
    public static float Ease(float speed) => 1f - Mathf.Exp(-speed * Time.deltaTime);
}

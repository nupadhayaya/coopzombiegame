using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// The opening: the crew in the back of the van, on the way to the first job. VanTalk has
// the words and the timing. CrewRoom starts it for everyone at once and ends it. Every
// machine builds its own van, far above the map, and works everything out from the time,
// so nothing here goes over the network.
public class VanRide : MonoBehaviour
{
    const float Speed = 5.5f;                   // meters per second
    const float SlowDown = 5.5f;                // seconds to roll to a stop
    const float Ground = -0.55f;                // under the van's floor
    const float BodySize = 1.06f;
    static readonly Vector3 Place = new Vector3(0f, 400f, 0f);

    // The four of you, then the new guy. The driver has his own chair.
    static readonly Vector3[] Seats =
    {
        new Vector3(-0.68f, 0f, 0.5f), new Vector3(0.68f, 0f, 0.5f), new Vector3(-0.68f, 0f, -0.22f), new Vector3(0.68f, 0f, -0.22f), new Vector3(0.68f, 0f, -1f)
    };
    static readonly Vector3 DriverSeat = new Vector3(-0.46f, 0f, 1.4f);

    class Person
    {
        public int who;
        public BodyLooks looks;
        public Vector3 seat;
        public float facing;        // degrees
        public float yaw, pitch;    // where the head is turned, from the way they sit
    }

    VanTalk.Script script;
    Transform root, van, outside, cord, doorL, doorR;
    readonly List<Person> people = new List<Person>();
    readonly List<Transform> road = new List<Transform>();
    readonly List<Transform> trees = new List<Transform>();
    readonly List<BodyLooks> watchers = new List<BodyLooks>();
    readonly List<Object> made = new List<Object>();
    Person newGuy, driver, me;
    Camera view;
    Light lamp, front;
    Material bulb;
    AudioSource engine, wind, voice, noises;
    AudioClip talkSound, bumpSound, doorSound, sputterSound, sniffSound, breathSound;
    float yaw, pitch, yawSpeed, pitchSpeed;
    float mouseAt = -10f;
    float lastTime;
    float nextSyllable;
    float endedAt = -10f;

    // ---- Every frame ----

    void LateUpdate()
    {
        bool on = CrewRoom.Riding;
        if (on && root == null) SetUp();
        if (!on && root != null) TakeDown();
        if (root == null) return;

        float time = CrewRoom.Instance.RideTime;
        Drive(time);
        foreach (Person person in people) Act(person, time);
        Look(time);
        Listen(time);
        if (!JoinMenu.Paused && Input.GetKeyDown(KeyCode.Space)) CrewRoom.Instance.VoteSkip();
        lastTime = time;
    }

    static float Rolling(VanTalk.Script script, float time) => Mathf.Clamp01(1f - (time - script.sputters) / SlowDown);

    static float Distance(VanTalk.Script script, float time)
    {
        if (time <= script.sputters) return Speed * time;
        float t = Mathf.Min(time - script.sputters, SlowDown);
        return Speed * (script.sputters + t - t * t / (2f * SlowDown));
    }

    // A hard bump every few seconds, never quite in time.
    static float Jolt(float time)
    {
        float beat = 2.7f;
        int number = Mathf.FloorToInt(time / beat);
        float since = time - number * beat - Mathf.PerlinNoise(number * 7.3f, 2.1f) * 1.6f;
        return since < 0f ? 0f : Mathf.Exp(-since * 5f) * Mathf.Sin(since * 24f);
    }

    void Drive(float time)
    {
        float speed = Rolling(script, time);
        float jolt = Jolt(time) * speed;
        float rough = speed * 0.5f;
        van.localPosition = new Vector3((Mathf.PerlinNoise(time * 1.1f, 4f) - 0.5f) * 0.03f * rough,
            (Mathf.PerlinNoise(time * 7f, 1f) - 0.5f) * 0.025f * rough + jolt * 0.035f, 0f);
        float roll = (Mathf.PerlinNoise(time * 0.9f, 8f) - 0.5f) * 5f * speed + jolt * 0.9f;
        van.localRotation = Quaternion.Euler((Mathf.PerlinNoise(time * 1.3f, 6f) - 0.5f) * 2f * speed + jolt * 0.7f, (Mathf.PerlinNoise(time * 0.4f, 3f) - 0.5f) * 3f * speed, roll);

        // The van stays put and the world goes by.
        float gone = Distance(script, time);
        for (int i = 0; i < road.Count; i++) road[i].localPosition = new Vector3(0f, Ground, (i - 11) * 4f - gone % 4f);
        for (int i = 0; i < trees.Count; i++)
        {
            Vector3 at = trees[i].localPosition;
            at.z = Mathf.Repeat(i * 6.1f - gone + 50f, trees.Count * 6.1f) - 50f;
            trees[i].localPosition = at;
        }
        for (int i = 0; i < watchers.Count; i++)
        {
            Vector3 at = WatcherAt(script, i) - Vector3.forward * gone;
            float facing = at.x > 0f ? -90f : 90f;       // facing the road
            if (i >= 3) Approach(script, watchers[i].Rig, i, time, ref at, out facing);
            watchers[i].transform.localPosition = at;
            watchers[i].transform.localRotation = Quaternion.Euler(0f, facing, 0f);
            if (i >= 3) watchers[i].Rig.Apply(watchers[i].Bones, 1f);
            watchers[i].gameObject.SetActive(Mathf.Abs(at.z) < 45f && (i < 3 || at.z < -1.9f));      // the last two only once you're past them
        }

        float open = DoorsOpen(script, time);
        float flap = open * speed * 14f;
        doorL.localRotation = Quaternion.Euler(0f, open * 112f + flap * Mathf.Sin(time * 5.3f), 0f);
        doorR.localRotation = Quaternion.Euler(0f, -open * 104f - flap * Mathf.Sin(time * 4.4f + 1f), 0f);

        cord.localRotation = Quaternion.Euler(Mathf.Sin(time * 3.1f) * 7f * speed + jolt * 14f, 0f, -roll * 4f + Mathf.Sin(time * 2.6f) * 5f * speed);
        float flicker = 0.85f + 0.15f * Mathf.PerlinNoise(time * 9f, 5f);
        if (time > script.sputters) flicker *= Mathf.PerlinNoise(time * 13f, 9f) > 0.42f ? 1f : 0.25f;
        if (time >= script.dark && time < script.back) flicker = 0f;
        else if (time >= script.back) flicker = 0.8f;
        lamp.intensity = 1.7f * flicker;
        bulb.SetColor("_EmissionColor", new Color(1f, 0.8f, 0.5f) * (0.1f + 2f * flicker));
        front.intensity = time < script.dark ? 45f * (0.35f + 0.65f * speed) : 0f;
        driver.looks.gameObject.SetActive(time < script.dark);
    }

    static float DoorsOpen(VanTalk.Script script, float time) => BodyRig.Smooth((time - script.jumps + 0.12f) / 0.28f);

    // Three beside the road, and later two behind the new guy.
    static Vector3 WatcherAt(VanTalk.Script script, int which)
    {
        if (which < 3) return new Vector3(which == 1 ? -3.9f : 3.7f, Ground, Distance(script, script.sees) + new[] { 1f, 9f, 13f }[which]);
        return new Vector3(which == 3 ? -1.7f : 1.9f, Ground, Distance(script, script.jumps) - (which == 3 ? 4.6f : 3.7f));
    }

    // Those two go and stand over him.
    static void Approach(VanTalk.Script script, BodyRig rig, int which, float time, ref Vector3 at, out float facing)
    {
        float side = which == 3 ? -1f : 1f;
        Vector3 him = new Vector3(side * 0.55f, Ground, Distance(script, script.jumps) - Distance(script, time) - 1.6f - (which == 3 ? 0.5f : -0.1f));
        Vector3 way = him - at;
        float walked = Mathf.Clamp(time - script.jumps - 1.1f, 0f, 60f) * 0.8f, whole = way.magnitude;
        float walking = walked <= 0f ? 0f : BodyRig.Smooth((whole - walked) / 0.3f);
        facing = Mathf.LerpAngle(0f, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, BodyRig.Smooth((time - script.jumps - 0.7f) / 0.8f));
        at = Vector3.MoveTowards(at, him, walked);
        Shamble(rig, walked / 0.84f, walking, BodyRig.Smooth((walked - whole) / 0.8f), which == 3 ? -12f : 8f);
    }

    // ---- People ----

    void Act(Person person, float time)
    {
        VanTalk.Line line = script.Now(time);
        bool talking = line != null && line.who == person.who;
        string move = talking ? line.move : "";
        float moving = talking ? time - line.at : 0f;
        if (line != null && line.move == "salute all" && !talking && person != newGuy && person != driver)
        {
            moving = time - line.at - 0.7f - 0.2f * (person.who % 3);       // the others catch on
            if (moving > 0f) move = "salute";
        }
        Transform body = person.looks.transform;
        Vector3 at = person.seat;
        float facing = person.facing;
        if (person == newGuy) NewGuyAt(script, time, ref at, ref facing);
        body.localPosition = at;
        body.localRotation = Quaternion.Euler(0f, facing, 0f);

        // Everyone looks at whoever is talking, or at what just happened. The driver doesn't.
        Vector3 toward = Focus(time) - (at + Vector3.up * 1.3f);
        float wantYaw = person == driver || talking ? 0f : Mathf.Clamp(Mathf.DeltaAngle(facing, Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg), -75f, 75f);
        float wantPitch = person == driver ? 4f : Mathf.Clamp(-Mathf.Atan2(toward.y, new Vector2(toward.x, toward.z).magnitude) * Mathf.Rad2Deg, -25f, 30f);
        if (talking && person != driver && me != null && person != me)
        {
            Person other = people.Find(p => p.who == line.to);
            Vector3 face = (other != null && other != person ? other.seat : me.seat) - at;      // to whoever it's for, or to you
            wantYaw = Mathf.Clamp(Mathf.DeltaAngle(facing, Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg), -75f, 75f);
        }
        person.yaw = Mathf.Lerp(person.yaw, wantYaw, BodyRig.Ease(person.who == 5 ? 9f : 4f));
        person.pitch = Mathf.Lerp(person.pitch, wantPitch, BodyRig.Ease(4f));

        BodyRig rig = person.looks.Rig;
        if (person == driver) SitDriving(rig, time, time > script.points);
        else if (person == newGuy) NewGuyPose(rig, script, time, person.yaw, person.pitch, talking);
        else Sit(rig, person.who, time, person.yaw, person.pitch, talking, move, moving);
        rig.Apply(person.looks.Bones, BodyRig.Ease(person == newGuy && time > script.jumps - 0.2f ? 24f : 12f));
    }

    static void NewGuyAt(VanTalk.Script script, float time, ref Vector3 at, ref float facing)
    {
        if (time < script.panics) return;
        float up = BodyRig.Smooth((time - script.panics) / 0.7f);
        float step = BodyRig.Smooth((time - script.jumps + 1.1f) / 0.8f);
        at = Vector3.Lerp(at, new Vector3(0.12f, 0f, -0.95f), up);
        at = Vector3.Lerp(at, new Vector3(0f, 0f, -1.3f), step);
        facing = Mathf.LerpAngle(facing, 180f, Mathf.Max(up * 0.35f, step));

        float since = time - script.jumps;
        if (since <= 0f) return;
        // Out of the van, he belongs to the road.
        float behind = Distance(script, time) - Distance(script, script.jumps);
        float slide = 1.4f * (1f - Mathf.Exp(-since * 3f));        // still rolling along a little
        at = new Vector3(0f, Mathf.Max(Ground, 0.12f + 0.9f * since - 5.4f * since * since), -1.3f - 1.6f * Mathf.Min(since, 0.35f) / 0.35f - behind + slide);
        facing = 180f;
    }

    public static void NewGuyPose(BodyRig rig, VanTalk.Script script, float time, float yaw, float pitch, bool talking)
    {
        float since = time - script.jumps;
        if (time < script.panics)
        {
            float nerves = Mathf.Lerp(0.35f, 1f, (time - script.sees) / 4f);
            SitScared(rig, time, nerves, yaw, pitch, talking);
        }
        else if (since < 0f) Shaking(rig, time, yaw, pitch);
        else if (since < 0.45f) Leap(rig);
        else if (since < 1.15f) Tumble(rig, (since - 0.45f) / 0.7f);
        else rig.LieDead();         // and he stays there
    }

    static void Legs(BodyRig rig, float wide, float ahead, float height)
    {
        for (int side = -1; side <= 1; side += 2)
            rig.Leg(side < 0 ? Bone.LegL : Bone.LegR, new Vector3(side * wide, BodyRig.Ankle + height, ahead + side * 0.02f), new Vector3(side * 0.2f, 0.6f, 1f), Quaternion.Euler(0f, side * 14f, 0f));
    }

    static void Hand(BodyRig rig, int side, float x, float y, float z, Vector3 inside)
    {
        Bone arm = side < 0 ? Bone.ArmL : Bone.ArmR;
        rig.Arm(arm, new Vector3(x * side, y, z), inside, Quaternion.identity);
        rig.SetFromParent(arm + 2, Quaternion.identity);
    }

    // On the bench. Everyone does it their own way.
    public static void Sit(BodyRig rig, int who, float time, float yaw, float pitch, bool talking, string move = "", float since = 0f)
    {
        float breath = Mathf.Sin(time * 1.6f + who);
        float jerk = who == 5 ? Mathf.PerlinNoise(time * 7f, 1.7f) - 0.5f : 0f;
        float nod = talking ? Mathf.Sin(time * 11f) * 2.5f : 0f;
        float lean = who == 2 ? 24f : who == 4 ? 15f : who == 5 ? 17f : who == 0 ? -9f : who == 3 ? -3f : 3f;
        float twist = yaw * 0.12f, tip = 0f;
        switch (move)       // what the back and the head do. The hands come after
        {
            case "point": lean = Mathf.Max(lean, 8f); twist = yaw * 0.35f; break;
            case "sniff": lean = 26f; twist = yaw * 0.6f; pitch = -14f - 7f * Mathf.Max(0f, Mathf.Sin(since * 9f)); break;
            case "nose": tip = -8f * Mathf.Max(0f, Mathf.Sin(since * 8f)); break;
            case "gag": lean = 12f + 20f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(since * 4.2f)), 2f); tip = 10f; yaw *= 0.4f; break;
            case "heave": lean = 9f + 9f * Mathf.Sin(since * 5.5f); tip = -9f; break;
            case "cheek": yaw += 32f * Mathf.Sin(since * 2.4f); tip = -8f; break;
            case "hammer": tip = 6f; yaw = Mathf.Lerp(yaw, -26f, BodyRig.Smooth((since - 1.4f) / 0.4f)); break;
            case "salute": case "salute all": lean = -2f; pitch = -4f; yaw *= 0.6f; break;
        }
        pitch += tip;
        rig.Hips(new Vector3(0f, 0.53f, who == 0 ? 0.08f : 0.02f), Quaternion.Euler(who == 0 ? -14f : -3f, 0f, 0f));
        rig.Set(Bone.Torso, Quaternion.Euler(lean + breath, twist, jerk * 5f));
        rig.Set(Bone.Head, Quaternion.Euler(pitch + nod + lean * 0.15f + jerk * 14f, yaw, (who == 2 ? 6f : 0f) + jerk * 16f));
        rig.SetFromParent(Bone.Jaw, Quaternion.identity);
        Legs(rig, who == 0 || who == 3 ? 0.24f : who == 1 ? 0.08f : 0.14f, who == 0 ? 0.52f : 0.42f, who == 5 ? 0.02f + 0.02f * Mathf.Sin(time * 21f) : 0f);

        Vector3 up = new Vector3(0f, 1f, 0.2f);
        switch (who)
        {
            case 0:     // arms crossed, sprawled out
                Hand(rig, 1, -0.02f, 0.83f, 0.2f, up);
                Hand(rig, -1, -0.02f, 0.77f, 0.25f, up);
                break;
            case 1:     // hands in her lap
                Hand(rig, 1, 0.03f, 0.67f, 0.25f, up);
                Hand(rig, -1, 0.05f, 0.65f, 0.28f, up);
                break;
            case 2:     // elbows on his knees, hands hanging
                Hand(rig, 1, 0.06f, 0.52f, 0.5f, new Vector3(-0.5f, 1f, 0f));
                Hand(rig, -1, 0.07f, 0.5f, 0.52f, new Vector3(0.5f, 1f, 0f));
                break;
            case 3:     // fists on his knees, like a statue
                Hand(rig, 1, 0.23f, 0.66f, 0.34f, new Vector3(-0.6f, 0.6f, 0.4f));
                Hand(rig, -1, 0.23f, 0.66f, 0.34f, new Vector3(0.6f, 0.6f, 0.4f));
                break;
            case 4:     // rubs his hands together
                float rub = Mathf.Sin(time * 4.5f) * 0.02f;
                Hand(rig, 1, 0.04f, 0.72f + rub, 0.36f, up);
                Hand(rig, -1, 0.04f, 0.72f - rub, 0.36f, up);
                break;
            default:    // scratches
                Hand(rig, 1, -0.08f, 0.82f + Mathf.Sin(time * 19f) * 0.03f, 0.27f, up);
                Hand(rig, -1, 0.2f, 0.68f, 0.28f, new Vector3(0.4f, 0.6f, 0.6f));
                break;
        }

        // The move for this line, on top of that.
        switch (move)
        {
            case "point":
                Vector3 aim = rig.Joint(Bone.ArmR) + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, -0.04f, 0.5f);
                Point(rig, aim, Quaternion.Euler(-90f, yaw, 0f), up);
                break;
            case "nose":        // wipes it on the back of his hand
                AtHead(rig, 1, 0.03f + 0.03f * Mathf.Sin(since * 8f), 0.09f, 0.15f);
                break;
            case "gag":
                AtHead(rig, 1, 0.02f, 0.05f, 0.15f);
                break;
            case "heave":       // a hand on his chest, then he wants room
                if (since < 1.2f) Hand(rig, 1, 0.03f, 0.88f, 0.24f, up);
                else Point(rig, rig.Joint(Bone.ArmR) + new Vector3(0.16f, -0.08f, 0.42f), Quaternion.Euler(-150f, 0f, 0f), up);
                break;
            case "cheek":
                AtHead(rig, 1, 0.1f, 0.07f + 0.03f * Mathf.Sin(since * 5f), 0.1f);
                break;
            case "hammer":
                if (since > 1.4f) Point(rig, rig.Joint(Bone.ArmL) + new Vector3(0.02f, 0.06f + 0.02f * Mathf.Sin(since * 6f), 0.36f), Quaternion.Euler(-80f, 0f, 0f), up, Bone.ArmL);
                break;
            case "salute": case "salute all":
                AtHead(rig, 1, 0.13f, 0.19f, 0.09f);
                break;
        }
    }

    static void Point(BodyRig rig, Vector3 wrist, Quaternion hand, Vector3 inside, Bone arm = Bone.ArmR) => rig.Arm(arm, wrist, inside, hand);

    // A hand to the face, wherever the head is turned.
    static void AtHead(BodyRig rig, int side, float x, float y, float z)
    {
        Vector3 spot = rig.At(Bone.Head) + rig.Turn(Bone.Head) * new Vector3(x * side, y, z);
        Hand(rig, side, spot.x * side, spot.y, spot.z, new Vector3(-side * 0.5f, 1f, 0.3f));
    }

    // One of the dead, on its way to him.
    public static void Shamble(BodyRig rig, float phase, float walking, float stoop, float tilt)
    {
        rig.Hips(new Vector3(0.03f * BodyRig.Wave(phase) * walking, 0.87f, 0f), Quaternion.Euler(4f, 0f, 3f * BodyRig.Wave(phase) * walking));
        rig.Set(Bone.Torso, Quaternion.Euler(12f + 24f * stoop, 5f * BodyRig.Wave(phase) * walking, 0f));
        rig.Set(Bone.Head, Quaternion.Euler(8f + 42f * stoop, 0f, tilt));
        rig.SetFromParent(Bone.Jaw, Quaternion.identity);
        for (int side = -1; side <= 1; side += 2)
        {
            BodyRig.Step step = BodyRig.StepAt(phase + (side < 0 ? 0f : 0.5f), 0.42f * walking, 0.64f, 0.05f * walking);
            rig.Leg(side < 0 ? Bone.LegL : Bone.LegR, new Vector3(side * 0.12f, BodyRig.Ankle + step.Up, step.Along), new Vector3(side * 0.2f, 0f, 1f), Quaternion.Euler(step.Tip * walking, side * 12f, 0f));
            Hand(rig, side, 0.22f, 0.86f - 0.1f * stoop, 0.12f + 0.2f * stoop, new Vector3(-side * 0.5f, 0f, 1f));
        }
    }

    static void SitScared(BodyRig rig, float time, float nerves, float yaw, float pitch, bool talking)
    {
        float rock = Mathf.Sin(time * Mathf.Lerp(2.2f, 6.5f, nerves)) * Mathf.Lerp(3f, 7f, nerves);
        float shake = (Mathf.PerlinNoise(time * 16f, 3f) - 0.5f) * 7f * nerves;
        rig.Hips(new Vector3(0f, 0.53f, 0.05f), Quaternion.identity);
        rig.Set(Bone.Torso, Quaternion.Euler(17f + rock, 0f, shake * 0.4f));
        rig.Set(Bone.Head, Quaternion.Euler(pitch + 4f + shake + (talking ? Mathf.Sin(time * 13f) * 3f : 0f), yaw, shake));
        rig.SetFromParent(Bone.Jaw, Quaternion.identity);
        Legs(rig, 0.07f, 0.36f, 0.015f + 0.02f * nerves * Mathf.Sin(time * 25f));
        // Holding on to himself
        Hand(rig, 1, -0.03f, 0.8f, 0.24f, new Vector3(0f, 1f, 0.2f));
        Hand(rig, -1, -0.03f, 0.75f, 0.29f, new Vector3(0f, 1f, 0.2f));
    }

    // On his feet, bent under the low roof, hands in his hair.
    static void Shaking(BodyRig rig, float time, float yaw, float pitch)
    {
        float shake = Mathf.PerlinNoise(time * 15f, 3f) - 0.5f;
        float sway = Mathf.Sin(time * 7f);
        rig.Hips(new Vector3(shake * 0.06f, 0.7f, -0.08f), Quaternion.Euler(16f, sway * 8f, 0f));
        rig.Set(Bone.Torso, Quaternion.Euler(33f + shake * 16f, sway * 12f, shake * 14f));
        rig.Set(Bone.Head, Quaternion.Euler(10f + shake * 26f, Mathf.Sin(time * 5f) * 45f, shake * 22f));
        rig.SetFromParent(Bone.Jaw, Quaternion.identity);
        for (int side = -1; side <= 1; side += 2)
        {
            rig.Leg(side < 0 ? Bone.LegL : Bone.LegR, new Vector3(side * 0.16f, BodyRig.Ankle, side * 0.08f), new Vector3(side * 0.3f, 0.2f, 1f), Quaternion.Euler(0f, side * 16f, 0f));
            Vector3 head = rig.At(Bone.Head) + rig.Turn(Bone.Head) * new Vector3(side * 0.13f, 0.16f, 0.02f);
            Hand(rig, side, head.x * side, head.y, head.z, new Vector3(-side * 0.6f, 0.2f, -1f));
        }
    }

    static void Leap(BodyRig rig)
    {
        rig.Hips(new Vector3(0f, 0.78f, 0f), Quaternion.Euler(24f, 0f, 0f));
        rig.Set(Bone.Torso, Quaternion.Euler(30f, 0f, 0f));
        rig.Set(Bone.Head, Quaternion.Euler(4f, 0f, 0f));
        rig.SetFromParent(Bone.Jaw, Quaternion.identity);
        rig.Leg(Bone.LegL, new Vector3(-0.12f, 0.34f, 0.5f), new Vector3(0f, 0.6f, 1f), Quaternion.Euler(-20f, 0f, 0f));
        rig.Leg(Bone.LegR, new Vector3(0.12f, 0.22f, -0.5f), new Vector3(0f, 0.3f, 1f), Quaternion.Euler(50f, 0f, 0f));
        Hand(rig, 1, 0.42f, 1.28f, 0.42f, new Vector3(-0.3f, 1f, 0f));
        Hand(rig, -1, 0.42f, 1.2f, 0.46f, new Vector3(0.3f, 1f, 0f));
    }

    static void Tumble(BodyRig rig, float share)
    {
        Quaternion over = Quaternion.Euler(share * 270f, share * 40f, 0f);
        rig.Hips(new Vector3(0f, 0.34f, 0f), over);
        rig.Set(Bone.Torso, over * Quaternion.Euler(38f, 0f, 0f));
        rig.Set(Bone.Head, over * Quaternion.Euler(64f, 0f, 0f));
        rig.SetFromParent(Bone.Jaw, Quaternion.identity);
        for (int side = -1; side <= 1; side += 2)
        {
            Bone leg = side < 0 ? Bone.LegL : Bone.LegR;
            rig.Leg(leg, rig.Joint(leg) + over * new Vector3(side * 0.05f, -0.2f, 0.36f), over * new Vector3(0f, 0.6f, 1f), over);
            Bone arm = side < 0 ? Bone.ArmL : Bone.ArmR;
            rig.Arm(arm, rig.Joint(arm) + over * new Vector3(-side * 0.08f, 0.05f, 0.34f), over * Vector3.up, over);
        }
    }

    // Standing, and nothing else.
    public static void Still(BodyRig rig, float time, float tilt)
    {
        rig.Hips(new Vector3(0f, 0.895f, 0f), Quaternion.identity);
        rig.Set(Bone.Torso, Quaternion.Euler(3f, 0f, 0f));
        rig.Set(Bone.Head, Quaternion.Euler(5f, 0f, tilt));
        rig.SetFromParent(Bone.Jaw, Quaternion.identity);
        for (int side = -1; side <= 1; side += 2)
        {
            rig.Leg(side < 0 ? Bone.LegL : Bone.LegR, new Vector3(side * 0.1f, BodyRig.Ankle, 0f), new Vector3(side * 0.2f, 0f, 1f), Quaternion.Euler(0f, side * 10f, 0f));
            Hand(rig, side, 0.26f, 0.88f, 0.03f, new Vector3(-side * 0.5f, 0f, 1f));
        }
    }

    // He never turns round.
    public static void SitDriving(BodyRig rig, float time, bool pointing)
    {
        float steer = Mathf.Sin(time * 0.8f) * 0.02f;
        rig.Hips(new Vector3(0f, 0.63f, 0f), Quaternion.identity);
        rig.Set(Bone.Torso, Quaternion.Euler(4f, 0f, 0f));
        rig.Set(Bone.Head, Quaternion.Euler(5f, 0f, 0f));
        rig.SetFromParent(Bone.Jaw, Quaternion.identity);
        Legs(rig, 0.14f, 0.5f, 0.1f);
        Vector3 up = new Vector3(0f, 1f, 0.2f);
        Hand(rig, -1, 0.17f, 0.99f + steer, 0.33f, up);
        if (pointing) Hand(rig, 1, 0.34f, 0.9f, 0.42f, up);         // at the gauge
        else Hand(rig, 1, 0.17f, 0.99f - steer, 0.33f, up);
    }

    // ---- Your eyes ----

    // What's worth looking at right now, from inside the van.
    Vector3 Focus(float time)
    {
        if (time > script.panics && time < script.jumps + 6f)
        {
            Vector3 at = newGuy.looks.transform.localPosition;
            return time < script.jumps ? at + Vector3.up * 1.2f : new Vector3(at.x, at.y + 0.9f, Mathf.Max(at.z, -14f));
        }
        if (time > script.points && time < script.back + 4f) return DriverSeat + new Vector3(0.1f, 1.25f, 0.1f);
        VanTalk.Line line = script.Now(time);
        if (line != null)
            foreach (Person person in people)
                if (person.who == line.who && person != me) return person.looks.transform.localPosition + Vector3.up * 1.25f;
        return newGuy.looks.gameObject.activeSelf && time < script.panics ? newGuy.seat + Vector3.up * 1.15f : new Vector3(0f, 1f, -1.6f);
    }

    void Look(float time)
    {
        float turned = JoinMenu.Paused ? 0f : Input.GetAxis("Mouse X") * 2f;
        float tilted = JoinMenu.Paused ? 0f : Input.GetAxis("Mouse Y") * 2f;
        if (Mathf.Abs(turned) + Mathf.Abs(tilted) > 0.02f) mouseAt = Time.time;

        // You lean in to see past the others when he goes for the doors.
        float lean = BodyRig.Smooth((time - script.panics - 0.3f) / 0.8f) * (1f - BodyRig.Smooth((time - script.jumps - 7f) / 1.5f));
        Vector3 eyes = me.seat + new Vector3(-Mathf.Sign(me.seat.x) * (0.16f + 0.34f * lean), 1.32f - 0.06f * lean, 0f);
        if (Time.time - mouseAt > 1.6f)
        {
            // Not touching the mouse? Then your eyes follow what's going on.
            Vector3 toward = Focus(time) - eyes;
            float wantYaw = Mathf.DeltaAngle(me.facing, Mathf.Atan2(toward.x, toward.z) * Mathf.Rad2Deg);
            float wantPitch = -Mathf.Atan2(toward.y, new Vector2(toward.x, toward.z).magnitude) * Mathf.Rad2Deg;
            yaw = Mathf.SmoothDamp(yaw, wantYaw, ref yawSpeed, 0.45f);
            pitch = Mathf.SmoothDamp(pitch, wantPitch, ref pitchSpeed, 0.45f);
        }
        else
        {
            yaw += turned;
            pitch -= tilted;
            yawSpeed = pitchSpeed = 0f;
        }
        yaw = Mathf.Clamp(yaw, -115f, 115f);
        pitch = Mathf.Clamp(pitch, -45f, 55f);
        view.transform.localPosition = eyes;
        view.transform.localRotation = Quaternion.Euler(pitch, me.facing + yaw, 0f);
    }

    // ---- Sound ----

    bool Passed(float moment, float time) => lastTime < moment && time >= moment;

    void Listen(float time)
    {
        float speed = Rolling(script, time);
        float fade = Mathf.Clamp01(time / 2.5f) * Mathf.Clamp01(1f - (time - script.black) / 0.6f);
        engine.volume = 0.5f * speed * fade;
        engine.pitch = 0.8f + 0.2f * speed + (time > script.sputters ? Mathf.PerlinNoise(time * 6f, 2f) * 0.25f - 0.15f : 0f);
        wind.volume = 0.55f * DoorsOpen(script, time) * speed * fade;

        if (Passed(script.jumps - 0.1f, time)) noises.PlayOneShot(doorSound, 1f);
        if (Passed(script.sputters, time)) noises.PlayOneShot(sputterSound, 0.9f);
        if (Mathf.Abs(Jolt(time)) > 0.55f && Mathf.Abs(Jolt(lastTime)) <= 0.55f && speed > 0.2f) noises.PlayOneShot(bumpSound, 0.35f * speed * fade);

        // Everyone mumbles in their own voice while their words appear.
        if (Passed(script.jumps + 0.45f, time)) noises.PlayOneShot(bumpSound, 0.6f);        // he lands
        VanTalk.Line line = script.Now(time);
        if (line != null && Passed(line.at + 0.05f, time))
        {
            if (line.move == "sniff" || line.move == "nose") noises.PlayOneShot(sniffSound, 0.6f);
            else if (line.move == "heave" || line.move == "gag") noises.PlayOneShot(breathSound, 0.7f);
        }
        if (line == null || line.who == VanTalk.Driver || JoinMenu.Paused || time < nextSyllable) return;
        int letters = Letters(line, time), stars = 0;
        if (letters >= line.text.Length) return;
        for (int i = 0; i < letters; i++) if (line.text[i] == '*') stars++;
        if (stars % 2 == 1) return;         // *heave* isn't a word
        nextSyllable = time + Random.Range(0.075f, 0.12f);
        float[] tone = { 0.95f, 1.45f, 0.72f, 0.8f, 1.12f, 1.25f, 1.3f };
        voice.pitch = tone[line.who] * Random.Range(0.9f, 1.12f);
        voice.PlayOneShot(talkSound, line.text.Contains("!") ? 0.9f : 0.5f);
    }

    static int Letters(VanTalk.Line line, float time) => Mathf.Min(line.text.Length, Mathf.FloorToInt((time - line.at) * 34f));

    // ---- What's drawn on top ----

    void OnGUI()
    {
        GUI.depth = -10;        // in front of everything else
        float after = Time.unscaledTime - endedAt;
        if (root == null)
        {
            if (after > 1.6f) return;
            RetroUI.Begin();
            RetroUI.Fill(new Rect(0, 0, RetroUI.W + 1, RetroUI.H + 1), new Color(0f, 0f, 0f, 1f - after / 1.6f));
            return;
        }
        if (JoinMenu.Paused || JoinMenu.Leaving) return;

        RetroUI.Begin();
        float time = CrewRoom.Instance.RideTime;
        VanTalk.Line line = script.Now(time);
        string speaker = line == null ? "" : line.who == VanTalk.NewGuy ? "NEW GUY" : line.who == VanTalk.Driver ? "DRIVER" : CrewAnimator.ShortName(line.who).ToUpper();
        string words = line == null ? "" : line.text.Substring(0, Letters(line, time));
        float dark = time < script.black ? 1f - Mathf.Clamp01((time - 1.2f) / 2.4f) : Mathf.Clamp01((time - script.black) / 0.5f);
        RetroMenu.Ride(speaker, words, line == null ? "" : line.text, line != null && line.who >= VanTalk.NewGuy, dark, time > script.black + 0.9f, CrewRoom.Instance.SkipVotes, CrewRoom.Instance.Count);
    }

    // ---- Building it, and clearing it away ----

    void SetUp()
    {
        script = CrewRoom.Instance.RideScript;
        int[] cast = CrewRoom.Instance.RideCast;
        lastTime = CrewRoom.Instance.RideTime;
        nextSyllable = 0f;
        root = new GameObject("Van ride").transform;
        root.position = Place;
        van = Child("Van", root);
        outside = Child("Outside", root);

        GameObject player = NetworkManager.Singleton.NetworkConfig.PlayerPrefab;
        BodyLooks crew = player.GetComponentInChildren<BodyLooks>(true);
        Material inside = Paint(crew.PaintOf(0), "VanInside"), out_ = Paint(crew.PaintOf(0), "VanOutside");
        Piece("VanBody", inside, van);
        doorL = Piece("VanDoorL", inside, van);
        doorR = Piece("VanDoorR", inside, van);
        doorL.localPosition = new Vector3(-0.96f, 0f, -1.75f);
        doorR.localPosition = new Vector3(0.96f, 0f, -1.75f);

        cord = Piece("VanCord", inside, van);
        cord.localPosition = new Vector3(0f, 1.74f, -0.32f);
        GameObject glass = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(glass.GetComponent<Collider>());
        glass.transform.SetParent(cord, false);
        glass.transform.localPosition = new Vector3(0f, -0.29f, 0f);
        glass.transform.localScale = new Vector3(0.06f, 0.075f, 0.06f);
        bulb = new Material(crew.PaintOf(0));
        bulb.SetTexture("_BaseMap", null);
        bulb.EnableKeyword("_EMISSION");
        made.Add(bulb);
        MeshRenderer shine = glass.GetComponent<MeshRenderer>();
        shine.sharedMaterial = bulb;
        shine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lamp = Lamp("Bulb", glass.transform.parent, new Vector3(0f, -0.34f, 0f), new Color(1f, 0.76f, 0.46f), 1.7f, 5f);
        lamp.shadows = LightShadows.Hard;
        Lamp("Dashboard", van, new Vector3(-0.2f, 1.05f, 1.75f), new Color(0.4f, 1f, 0.6f), 0.28f, 1.6f);

        front = Lamp("Headlights", van, new Vector3(0f, 0.2f, 2.5f), new Color(1f, 0.92f, 0.75f), 45f, 34f);
        front.type = LightType.Spot;
        front.spotAngle = 74f;
        front.transform.localRotation = Quaternion.Euler(4f, 0f, 0f);

        Light tail = Lamp("Tail lights", van, new Vector3(0f, 0.3f, -1.9f), new Color(1f, 0.16f, 0.09f), 38f, 24f);
        tail.type = LightType.Spot;
        tail.spotAngle = 56f;
        tail.innerSpotAngle = 10f;
        tail.transform.localRotation = Quaternion.Euler(2f, 180f, 0f);

        for (int i = 0; i < 24; i++) road.Add(Piece("VanRoad", out_, outside));
        var dice = new System.Random(11);
        for (int i = 0; i < 17; i++)
        {
            Transform tree = Piece(i % 3 == 0 ? "VanPole" : "VanTree", out_, outside);
            float side = i % 2 == 0 ? 1f : -1f;
            tree.localPosition = new Vector3(side * (4.2f + 3.5f * (float)dice.NextDouble()), Ground, 0f);
            tree.localRotation = Quaternion.Euler(0f, i % 3 == 0 ? 0f : dice.Next(360), 0f);
            tree.localScale = Vector3.one * (0.9f + 0.6f * (float)dice.NextDouble());
            trees.Add(tree);
        }

        for (int i = 0; i < cast.Length; i++) people.Add(NewPerson(crew, cast[i], Seats[i]));
        newGuy = NewPerson(crew, VanTalk.NewGuy, Seats[4]);
        driver = NewPerson(crew, VanTalk.Driver, DriverSeat);
        driver.facing = 0f;
        people.Add(newGuy);
        people.Add(driver);

        // Someone who joined just now has a seat, but no lines.
        int mine = Mathf.Clamp(CrewRoom.Instance.SlotOf(NetworkManager.Singleton.LocalClientId), 0, 3);
        me = mine < cast.Length ? people[mine] : new Person { who = -1, seat = Seats[mine], facing = Seats[mine].x < 0f ? 90f : -90f };
        if (me.looks != null) me.looks.OnlyShadow();

        BodyLooks dead = ZombieLooks();
        for (int i = 0; i < 5 && dead != null; i++)
        {
            BodyLooks watcher = Instantiate(dead, outside);
            watcher.Wear(i);
            if (i == 0) watcher.Lose(BodyLooks.Lost.Jaw, Vector3.zero, false);      // the one he can't stop looking at
            Still(watcher.Rig, 0f, i % 2 == 0 ? 8f : -12f);
            watcher.Rig.Apply(watcher.Bones, 1f);
            watchers.Add(watcher);
        }

        view = new GameObject("Eyes").AddComponent<Camera>();
        view.transform.SetParent(van, false);
        view.depth = 10f;
        view.fieldOfView = 66f;
        view.nearClipPlane = 0.04f;
        view.farClipPlane = 70f;
        yaw = pitch = 0f;
        mouseAt = -10f;

        engine = Speaker("Van/Engine", true);
        wind = Speaker("Van/Wind", true);
        voice = Speaker(null, false);
        noises = Speaker(null, false);
        talkSound = Resources.Load<AudioClip>("Van/Talk");
        bumpSound = Resources.Load<AudioClip>("Van/Bump");
        doorSound = Resources.Load<AudioClip>("Van/Doors");
        sputterSound = Resources.Load<AudioClip>("Van/Sputter");
        sniffSound = Resources.Load<AudioClip>("Van/Sniff");
        breathSound = Resources.Load<AudioClip>("Van/Breath");

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void TakeDown()
    {
        endedAt = Time.unscaledTime;
        Destroy(root.gameObject);
        foreach (Object thing in made) Destroy(thing);
        made.Clear();
        people.Clear();
        road.Clear();
        trees.Clear();
        watchers.Clear();
        root = null;
    }

    Person NewPerson(BodyLooks original, int who, Vector3 seat)
    {
        BodyLooks looks = Instantiate(original, van);
        looks.transform.localScale = Vector3.one * BodySize;
        looks.Wear(who);
        PistolModel pistol = looks.GetComponentInChildren<PistolModel>(true);
        if (pistol != null) pistol.gameObject.SetActive(false);
        return new Person { who = who, looks = looks, seat = seat, facing = seat.x < 0f ? 90f : -90f };
    }

    static BodyLooks ZombieLooks()
    {
        foreach (NetworkPrefab prefab in NetworkManager.Singleton.NetworkConfig.Prefabs.Prefabs)
            if (prefab.Prefab != null && prefab.Prefab.TryGetComponent(out Zombie _)) return prefab.Prefab.GetComponentInChildren<BodyLooks>(true);
        return null;
    }

    static Transform Child(string title, Transform parent)
    {
        Transform child = new GameObject(title).transform;
        child.SetParent(parent, false);
        return child;
    }

    // The same kind of material the characters use, with another picture.
    Material Paint(Material like, string picture)
    {
        Material paint = new Material(like);
        paint.SetTexture("_BaseMap", Resources.Load<Texture2D>("Van/" + picture));
        paint.SetFloat("_Cull", 0f);
        made.Add(paint);
        return paint;
    }

    static Transform Piece(string shape, Material paint, Transform parent)
    {
        Transform piece = Child(shape, parent);
        Mesh[] found = Resources.LoadAll<Mesh>("Van/" + shape);
        if (found.Length > 0) piece.gameObject.AddComponent<MeshFilter>().sharedMesh = found[0];
        piece.gameObject.AddComponent<MeshRenderer>().sharedMaterial = paint;
        return piece;
    }

    static Light Lamp(string title, Transform parent, Vector3 at, Color color, float strength, float reach)
    {
        Light light = Child(title, parent).gameObject.AddComponent<Light>();
        light.transform.localPosition = at;
        light.type = LightType.Point;
        light.color = color;
        light.intensity = strength;
        light.range = reach;
        return light;
    }

    AudioSource Speaker(string clip, bool loop)
    {
        AudioSource source = root.gameObject.AddComponent<AudioSource>();
        source.spatialBlend = 0f;
        source.loop = loop;
        source.playOnAwake = false;
        if (clip == null) return source;
        source.clip = Resources.Load<AudioClip>(clip);
        source.volume = 0f;
        source.Play();
        return source;
    }
}

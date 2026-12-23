using UnityEngine;
using UnityEngine.Rendering;

// Your own hands and pistol, on your own screen only. It sways when you turn, kicks when
// you shoot, tilts for a reload, drops when you sprint and pulls back from walls.
public class GunView : MonoBehaviour
{
    [SerializeField] PistolModel pistol;
    [SerializeField] MeshFilter handL, handR, foreL, foreR;     // the character's own hands and sleeves

    [Header("Where you hold it (from your eyes)")]
    [SerializeField] Vector3 hip = new Vector3(0.105f, -0.112f, 0.37f);
    [SerializeField] Vector3 sights = new Vector3(0f, -0.0605f, 0.31f);
    [SerializeField] Vector3 running = new Vector3(0.12f, -0.15f, 0.36f);
    [SerializeField] Vector3 runningTurn = new Vector3(16f, -46f, 10f);

    [Header("Feel")]
    [SerializeField] float kickBack = 0.055f;       // meters
    [SerializeField] float kickUp = 9f;             // degrees
    [SerializeField] float kickSettle = 11f;        // higher settles faster
    [SerializeField] float swayTurn = 1.1f;         // how far it lags behind when you turn
    [SerializeField] float bobSize = 0.011f;
    [SerializeField] float wallDistance = 0.62f;    // closer than this, you pull it back

    Gun gun;
    PlayerMove move;
    PlayerHealth health;
    PlankBag planks;
    CrewAnimator crew;
    Transform eye;
    int wearing = -1;
    float kick, slideBack, sprint, low = 1f, wall, stride;
    Vector2 sway;
    float whipAt = -10f;
    float drop;             // dips when you land or get hit
    bool wasGrounded = true;

    void Awake()
    {
        gun = GetComponentInParent<Gun>();
        move = GetComponentInParent<PlayerMove>();
        health = GetComponentInParent<PlayerHealth>();
        planks = GetComponentInParent<PlankBag>();
        crew = GetComponentInParent<CrewAnimator>();
        eye = transform.parent;
        foreach (Renderer part in GetComponentsInChildren<Renderer>(true)) part.shadowCastingMode = ShadowCastingMode.Off;
        Show(false);
    }

    void Show(bool on)
    {
        foreach (Transform part in transform) if (part.gameObject.activeSelf != on) part.gameObject.SetActive(on);
    }

    public void Fire()
    {
        kick = 1f;
        slideBack = 1f;
        pistol.Fire(move.Velocity);
    }

    // Out of bullets, so it becomes a hammer.
    public void Whip() => whipAt = Time.time;

    void LateUpdate()
    {
        if (!gun.IsSpawned) return;
        if (!gun.IsOwner)
        {
            gameObject.SetActive(false);        // everyone else sees the character's hands instead
            return;
        }
        if (crew.Looks.Look < 0) return;
        if (crew.Looks.Look != wearing) Wear();

        bool busy = move.IsCarrying || ReviveHands.Busy || GasRun.HandsBusy || planks != null && planks.Busy;
        Show(health.IsUp && low < 0.98f || health.IsUp && !busy);
        Feel(busy);
        Place();
    }

    void Wear()
    {
        wearing = crew.Looks.Look;
        BodyLooks.Outfit outfit = crew.Looks.Wearing;
        Wear(handL, outfit, Bone.HandL);
        Wear(handR, outfit, Bone.HandR);
        Wear(foreL, outfit, Bone.ForeL);
        Wear(foreR, outfit, Bone.ForeR);
    }

    static void Wear(MeshFilter part, BodyLooks.Outfit outfit, Bone bone)
    {
        part.sharedMesh = outfit.parts[(int)bone];
        part.GetComponent<MeshRenderer>().sharedMaterial = outfit.paint;
    }

    void Feel(bool busy)
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        float speed = move.Velocity.magnitude;
        kick = Mathf.Lerp(kick, 0f, BodyRig.Ease(kickSettle));
        slideBack = Mathf.MoveTowards(slideBack, gun.IsEmpty ? 1f : 0f, 13f * dt);      // locks open on an empty magazine
        sprint = Mathf.Lerp(sprint, move.Sprinting && speed > 5f && !gun.Reloading ? 1f : 0f, BodyRig.Ease(9f));
        low = Mathf.Lerp(low, busy || !health.IsUp || move.Traversing || move.KnockedDown ? 1f : 0f, BodyRig.Ease(9f));

        if (move.Grounded && !move.Sliding) stride += speed * dt / 1.9f;
        if (move.Grounded && !wasGrounded) drop = 1f;
        wasGrounded = move.Grounded;
        drop = Mathf.Lerp(drop, 0f, BodyRig.Ease(8f));

        Vector2 turn = JoinMenu.Paused ? Vector2.zero : new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y"));
        sway = Vector2.Lerp(sway, Vector2.ClampMagnitude(turn * swayTurn, 5f), BodyRig.Ease(9f));

        bool near = Physics.Raycast(eye.position, eye.forward, out RaycastHit hit, wallDistance, GameLayers.World, QueryTriggerInteraction.Ignore);
        wall = Mathf.Lerp(wall, near ? 1f - Mathf.InverseLerp(0.2f, wallDistance, hit.distance) : 0f, BodyRig.Ease(12f));
    }

    void Place()
    {
        float aiming = gun.Aiming;
        float steady = 1f - 0.8f * aiming;
        float moving = Mathf.Clamp01(move.Velocity.magnitude / 5f) * (move.Grounded && !move.Sliding ? 1f : 0.2f);
        Vector2 bob = new Vector2(Mathf.Cos(stride * Mathf.PI), -Mathf.Abs(Mathf.Sin(stride * Mathf.PI))) * (bobSize * moving);
        bob.y += Mathf.Sin(Time.time * 1.6f) * 0.0018f;

        Vector3 at = Vector3.Lerp(hip, sights, aiming) + (Vector3)(bob * steady);
        at += new Vector3(-sway.x * 0.0035f * steady, -sway.y * 0.0035f * steady - low * 0.35f - drop * 0.03f, -kick * kickBack - wall * 0.12f);
        Quaternion turn = Quaternion.Euler(-kick * Mathf.Lerp(kickUp, kickUp * 0.45f, aiming) - wall * 30f + low * 30f + drop * 4f,
            Mathf.Lerp(-2.5f, 0f, aiming), Mathf.Lerp(-1.5f, 0f, aiming) + kick * 2f);
        turn *= Quaternion.Euler(sway.y * 1.1f * steady, -sway.x * 1.1f * steady, sway.x * 0.9f * steady);

        at = Vector3.Lerp(at, running + (Vector3)(bob * 2f) + Vector3.down * (low * 0.3f), sprint);
        turn = Quaternion.Slerp(turn, Quaternion.Euler(runningTurn), sprint);

        // Hitting with it: up to the right, then down across.
        float w = Mathf.Clamp01((Time.time - whipAt) / 0.5f);
        float raise = w >= 1f ? 0f : w < 0.2f ? BodyRig.Smooth(w / 0.2f) : 1f - BodyRig.Smooth((w - 0.2f) / 0.14f);
        float down = w >= 1f || w < 0.2f ? 0f : w < 0.36f ? BodyRig.Smooth((w - 0.2f) / 0.14f) : 1f - BodyRig.Smooth((w - 0.42f) / 0.58f);
        at += new Vector3(0.06f, 0.1f, -0.06f) * raise + new Vector3(-0.16f, -0.03f, 0.1f) * down;
        turn *= Quaternion.Euler(-42f * raise + 46f * down, -30f * down, -14f * raise + 38f * down);

        // Reloading: tip it over, swap the magazine, tap it home.
        float t = gun.ReloadShare;
        float tilt = gun.Reloading ? BodyRig.Smooth(t / 0.14f) * (1f - BodyRig.Smooth((t - 0.84f) / 0.16f)) : 0f;
        at += new Vector3(-0.05f, 0.07f, 0.05f) * tilt;
        turn *= Quaternion.Euler(-26f * tilt, 10f * tilt, -34f * tilt);
        if (gun.Reloading) at.y += 0.022f * Mathf.Exp(-Mathf.Pow((t - 0.68f) / 0.035f, 2f));

        Transform hold = pistol.transform;
        hold.localPosition = at;
        hold.localRotation = turn;
        pistol.Pose(slideBack, !gun.Reloading || t < 0.13f || t > 0.6f);
        pistol.SlideMagazine(gun.Reloading ? (t < 0.13f ? t / 0.13f * 0.05f : 0.05f * (1f - BodyRig.Smooth((t - 0.6f) / 0.08f))) : 0f);
        gun.MuzzleIsAt(hold.TransformPoint(PistolModel.Muzzle));

        Hands(at, turn, t, tilt);
    }

    void Hands(Vector3 at, Quaternion turn, float t, float tilt)
    {
        Quaternion fist = Quaternion.Euler(-90f, 0f, 0f);
        Vector3 right = at + turn * new Vector3(0.012f, -0.045f, -0.106f);
        Vector3 left = at + turn * new Vector3(-0.066f, -0.074f, -0.108f);
        Quaternion leftTurn = turn * Quaternion.Euler(4f, 36f, 14f) * fist;

        if (gun.Reloading)
        {
            Vector3 grab = at + turn * new Vector3(-0.008f, -0.215f, -0.055f);
            Vector3 home = at + turn * new Vector3(-0.008f, -0.165f, -0.052f);
            Vector3 pocket = new Vector3(-0.2f, -0.5f, 0.16f);
            left = t < 0.16f ? Between(left, grab, t / 0.16f)
                : t < 0.36f ? Between(grab, pocket, (t - 0.16f) / 0.2f)
                : t < 0.6f ? Between(pocket, grab, (t - 0.36f) / 0.24f)
                : t < 0.68f ? Between(grab, home, (t - 0.6f) / 0.08f)
                : Between(home, left, (t - 0.72f) / 0.18f);
            float holding = BodyRig.Smooth(t / 0.14f) * (1f - BodyRig.Smooth((t - 0.72f) / 0.18f));
            leftTurn = Quaternion.Slerp(leftTurn, turn * Quaternion.Euler(-62f, 24f, -10f) * fist, holding);
        }

        Put(handR.transform, foreR.transform, right, turn * fist, new Vector3(0.22f, -0.36f, 0.04f));
        Put(handL.transform, foreL.transform, left, leftTurn, new Vector3(-0.24f, -0.36f, 0.08f));
    }

    static Vector3 Between(Vector3 a, Vector3 b, float t) => Vector3.Lerp(a, b, BodyRig.Smooth(t));

    // The forearm runs from the wrist back toward an elbow you can't see.
    static void Put(Transform hand, Transform fore, Vector3 wrist, Quaternion turn, Vector3 elbow)
    {
        hand.localPosition = wrist;
        hand.localRotation = turn;
        Vector3 along = (wrist - elbow).normalized;
        fore.localPosition = wrist - along * 0.245f;
        fore.localRotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(Vector3.up, along), -along);
    }
}

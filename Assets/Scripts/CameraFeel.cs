using UnityEngine;

// Makes the view move like a body: footsteps, leaning, landing, pain and speed.
// Your aim stays where you point it, except for a moment when something hits you.
[RequireComponent(typeof(PlayerMove))]
public class CameraFeel : MonoBehaviour
{
    [Tooltip("0 turns all of this off, for anyone who gets motion sick.")]
    [SerializeField, Range(0f, 1.5f)] float strength = 1f;

    [Header("Footsteps")]
    [SerializeField] float strideLength = 1.9f;     // meters per step
    [SerializeField] float bobUp = 0.065f;
    [SerializeField] float bobSide = 0.035f;
    [SerializeField] float stepTilt = 0.5f;         // degrees, side to side with each step

    [Header("Breathing (stronger the more tired you are)")]
    [SerializeField] float breathRest = 0.004f;
    [SerializeField] float breathTired = 0.03f;

    [Header("Leaning (degrees)")]
    [SerializeField] float strafeLean = 1.2f;
    [SerializeField] float slideLean = 3.5f;
    [SerializeField] float vaultLean = 7f;

    [Header("Speed")]
    [SerializeField] float sprintFov = 4f;
    [SerializeField] float slideFov = 5f;

    [Header("Shooting")]
    [SerializeField] float aimFov = -13f;           // zooms in a little when you aim

    [Header("Landing")]
    [SerializeField] float landingKick = 0.24f;
    [SerializeField] float stiffness = 130f;
    [SerializeField] float damping = 14f;

    [Header("Being hit")]
    [SerializeField] float hitTurn = 4.5f;          // degrees, for the biggest hit
    [SerializeField] float hitPush = 0.12f;         // meters
    [SerializeField] float hitFade = 2.2f;          // higher settles faster

    [Header("Being badly hurt")]
    [SerializeField] float limpDip = 0.13f;         // how far you sink onto the bad leg
    [SerializeField] float limpTilt = 3f;
    [SerializeField] float limpDrag = 0.4f;         // share of speed lost on the bad leg
    [SerializeField] float tremble = 0.6f;          // degrees

    [Header("On the ground")]
    [SerializeField] float downDrop = 1.1f;         // how low your eyes are
    [SerializeField] float downTilt = 14f;
    [SerializeField] float watchDistance = 2.6f;    // behind the teammate you watch when you're dead

    const float SlideDrop = 0.7f;

    PlayerMove move;
    Transform view;
    Vector3 restPosition;
    float baseFov;
    float drop;
    float stride;
    float bobAmount;
    float breath;
    float lean;
    float dip;
    float dipSpeed;
    float shake;            // 0 to 1
    float kick, kickSpeed;  // degrees, from shooting
    PlayerHealth health;
    Gun gun;
    int watching;

    // PlayerMove slows down by this much on each step of the bad leg.
    public float LimpShare { get; private set; } = 1f;

    void Start()
    {
        move = GetComponent<PlayerMove>();
        health = GetComponent<PlayerHealth>();
        gun = GetComponent<Gun>();
        view = move.View.transform;
        restPosition = view.localPosition;
        baseFov = move.View.fieldOfView;
    }

    // Called when the player touches down. The harder the fall, the bigger the dip.
    public void Land(float speed)
    {
        dipSpeed -= Mathf.Clamp(speed, 0f, 14f) * landingKick;
    }

    // Called for each shot. The view jumps up and settles back, so fast shots climb.
    public void Kick(float degrees)
    {
        kick += degrees * 0.55f;
        kickSpeed += degrees * 14f;
    }

    // Called when something hurts you. Hits close together add up.
    public void Hit(int damage)
    {
        shake = Mathf.Clamp01(shake + 0.25f + damage / 40f);
    }

    public void Shake(float amount) => shake = Mathf.Max(shake, amount);

    // The dead look over a teammate's shoulder. False if nobody is left to watch.
    bool WatchTeammate()
    {
        var others = PlayerHealth.All.FindAll(p => p != health && !p.IsDead);
        if (others.Count == 0) return false;
        if (!JoinMenu.Paused && Input.GetMouseButtonDown(0)) watching++;

        Vector3 from = others[watching % others.Count].transform.position + Vector3.up * 0.7f;
        Quaternion look = Quaternion.Euler(move.Pitch, move.WatchYaw, 0f);
        Vector3 back = look * Vector3.back;
        float distance = Physics.SphereCast(from, 0.2f, back, out RaycastHit wall, watchDistance,
            GameLayers.World, QueryTriggerInteraction.Ignore) ? wall.distance : watchDistance;
        view.SetPositionAndRotation(from + back * distance, look);
        return true;
    }

    // Smooth noise from -1 to 1.
    static float Wobble(float channel, float speed) => Mathf.PerlinNoise(channel * 17.3f, Time.time * speed) * 2f - 1f;

    void LateUpdate()
    {
        if (!move.IsSpawned || !move.IsOwner) return;

        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        float speed = move.Velocity.magnitude;
        bool stepping = move.Grounded && !move.Sliding && !move.Traversing;

        if (health.IsDead && WatchTeammate()) return;

        // Falling over and getting back up take a moment.
        bool fallen = !health.IsUp || move.KnockedDown;
        drop = Mathf.MoveTowards(drop, fallen ? downDrop : move.Sliding ? SlideDrop : 0f,
            (fallen || drop > SlideDrop ? 2.4f : SlideDrop / Mathf.Max(move.SlideCameraTime, 0.01f)) * dt);

        // Steps follow the distance you cover, so they always match your speed.
        if (stepping) stride += speed / strideLength * dt;
        bobAmount = Mathf.MoveTowards(bobAmount, stepping ? speed / 6f : 0f, 5f * dt);
        float up = -Mathf.Abs(Mathf.Sin(stride * Mathf.PI)) * bobUp * bobAmount;
        float side = Mathf.Cos(stride * Mathf.PI) * bobSide * bobAmount;

        // Heavy breathing when your stamina is low.
        breath += Mathf.Lerp(1.4f, 5.5f, move.Tiredness) * dt;
        up += Mathf.Sin(breath) * Mathf.Lerp(breathRest, breathTired, move.Tiredness * move.Tiredness);

        // A spring, so landings sink and settle instead of snapping.
        dipSpeed += (-stiffness * dip - damping * dipSpeed) * dt;
        dip = Mathf.Clamp(dip + dipSpeed * dt, -0.45f, 0.1f);

        float sideways = Vector3.Dot(move.Velocity, transform.right) / 6f;
        float wantedLean = health.IsDead ? downTilt * 4f : fallen ? downTilt : move.Traversing ? vaultLean : move.Sliding ? slideLean : -sideways * strafeLean;
        lean = Mathf.Lerp(lean, wantedLean, 1f - Mathf.Exp(-10f * dt));

        float step = Mathf.Cos(stride * Mathf.PI) * stepTilt * bobAmount;

        // Limping: every second step sinks, tips over and loses speed.
        float hurt = health.Hurt;
        float limp = health.Limp;
        bool badLeg = Mathf.FloorToInt(stride) % 2 == 1;
        float weight = badLeg && stepping && speed > 0.5f ? Mathf.Sin(Mathf.Repeat(stride, 1f) * Mathf.PI) * limp : 0f;
        LimpShare = 1f - weight * limpDrag;
        up -= weight * limpDip;
        step += weight * limpTilt + Wobble(1f, 3f) * tremble * hurt * hurt;

        kickSpeed += (-210f * kick - 24f * kickSpeed) * dt;
        kick = Mathf.Clamp(kick + kickSpeed * dt, -1f, 9f);

        // A hit knocks the view around, then settles.
        shake = Mathf.MoveTowards(shake, 0f, hitFade * dt);
        float jolt = shake * Mathf.Sqrt(shake) * strength;
        Vector3 knock = new Vector3(Wobble(2f, 22f), Wobble(3f, 22f), Wobble(4f, 22f) * 1.4f) * (hitTurn * jolt);
        Vector3 push = new Vector3(Wobble(5f, 22f), Wobble(6f, 22f), 0f) * (hitPush * jolt);

        float wantedFov = move.Sliding ? slideFov : move.Sprinting && speed > 6f ? sprintFov : 0f;
        if (gun != null) wantedFov = Mathf.Lerp(wantedFov, aimFov / Mathf.Max(strength, 0.01f), gun.Aiming);
        move.View.fieldOfView = Mathf.Lerp(move.View.fieldOfView, baseFov + wantedFov * strength, 1f - Mathf.Exp(-(gun != null && gun.Aiming > 0f ? 16f : 7f) * dt));

        view.localPosition = restPosition + new Vector3(side * strength, (up + dip) * strength - drop, 0f) + push;
        view.localRotation = Quaternion.Euler(move.Pitch + knock.x - kick, knock.y, (lean + step) * strength + knock.z);
    }
}

using UnityEngine;

// Makes the view move like a body: footsteps, leaning, landing and speed.
// It only changes how the camera looks. Your aim direction never moves.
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

    [Header("Landing")]
    [SerializeField] float landingKick = 0.24f;
    [SerializeField] float stiffness = 130f;
    [SerializeField] float damping = 14f;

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

    void Start()
    {
        move = GetComponent<PlayerMove>();
        view = move.View.transform;
        restPosition = view.localPosition;
        baseFov = move.View.fieldOfView;
    }

    // Called when the player touches down. The harder the fall, the bigger the dip.
    public void Land(float speed)
    {
        dipSpeed -= Mathf.Clamp(speed, 0f, 14f) * landingKick;
    }

    void LateUpdate()
    {
        if (!move.IsSpawned || !move.IsOwner) return;

        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        float speed = move.Velocity.magnitude;
        bool stepping = move.Grounded && !move.Sliding && !move.Traversing;

        drop = Mathf.MoveTowards(drop, move.Sliding ? SlideDrop : 0f,
            SlideDrop / Mathf.Max(move.SlideCameraTime, 0.01f) * dt);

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
        float wantedLean = move.Traversing ? vaultLean : move.Sliding ? slideLean : -sideways * strafeLean;
        lean = Mathf.Lerp(lean, wantedLean, 1f - Mathf.Exp(-10f * dt));

        float step = Mathf.Cos(stride * Mathf.PI) * stepTilt * bobAmount;

        float wantedFov = move.Sliding ? slideFov : move.Sprinting && speed > 6f ? sprintFov : 0f;
        move.View.fieldOfView = Mathf.Lerp(move.View.fieldOfView, baseFov + wantedFov * strength, 1f - Mathf.Exp(-7f * dt));

        view.localPosition = restPosition + new Vector3(side * strength, (up + dip) * strength - drop, 0f);
        view.localRotation = Quaternion.Euler(move.Pitch, 0f, (lean + step) * strength);
    }
}

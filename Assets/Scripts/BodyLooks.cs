using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

// The body you see on a zombie, a crew member or a corpse. It picks an outfit and
// swings the legs as the body moves. It's only for looks, so every machine does its own.
public class BodyLooks : MonoBehaviour
{
    [SerializeField] GameObject[] looks;                // one per outfit
    [SerializeField] bool chosenByHost;                 // a corpse keeps the outfit it had
    [SerializeField] bool hideFromOwner;                // you don't see your own body

    [Header("Arms (degrees up from hanging)")]
    [SerializeField] float leftArmUp = 80f;
    [SerializeField] float rightArmUp = 74f;
    [SerializeField] float leftArmIn;

    [Header("Walking")]
    [SerializeField] bool walks = true;
    [SerializeField] float stepLength = 0.62f;
    [SerializeField] float legSwing = 32f;
    [SerializeField] float armSwing = 6f;
    [SerializeField] float sway = 7f;                   // the head and body rock with each step

    NetworkObject owner;
    Transform head, torso, leftArm, rightArm, leftLeg, rightLeg;
    Vector3 lastPosition;
    float speed;
    float steps;

    public int Look { get; private set; } = -1;

    void Awake()
    {
        owner = GetComponentInParent<NetworkObject>();
        foreach (GameObject look in looks) look.SetActive(false);
    }

    public void Wear(int look)
    {
        if (looks.Length == 0 || look < 0) return;
        Look = look % looks.Length;
        for (int i = 0; i < looks.Length; i++) looks[i].SetActive(i == Look);

        Transform body = looks[Look].transform;
        head = body.Find("Head");
        torso = body.Find("Torso");
        leftArm = body.Find("ArmL");
        rightArm = body.Find("ArmR");
        leftLeg = body.Find("LegL");
        rightLeg = body.Find("LegR");
        steps = Random.value * 2f;
        lastPosition = transform.position;
        Pose(0f);

        if (!hideFromOwner || owner == null || !owner.IsOwner) return;
        foreach (Renderer part in body.GetComponentsInChildren<Renderer>(true))
            part.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
    }

    void Update()
    {
        if (Look < 0)
        {
            if (chosenByHost || owner == null || !owner.IsSpawned) return;
            Wear((int)((owner.IsPlayerObject ? owner.OwnerClientId : owner.NetworkObjectId) % (ulong)looks.Length));
        }
        if (!walks) return;

        Vector3 moved = transform.position - lastPosition;
        lastPosition = transform.position;
        moved.y = 0f;
        float distance = moved.magnitude;
        if (distance > 2f) distance = 0f;       // teleported
        speed = Mathf.Lerp(speed, distance / Mathf.Max(Time.deltaTime, 0.001f), 1f - Mathf.Exp(-10f * Time.deltaTime));
        steps += distance / stepLength;
        Pose(Mathf.Clamp01(speed / 1.2f));
    }

    void Pose(float amount)
    {
        float swing = Mathf.Sin(steps * Mathf.PI) * amount;
        float rock = Mathf.Cos(steps * Mathf.PI) * amount * sway;
        leftLeg.localRotation = Quaternion.Euler(swing * legSwing, 0f, 0f);
        rightLeg.localRotation = Quaternion.Euler(-swing * legSwing, 0f, 0f);
        leftArm.localRotation = Quaternion.Euler(-leftArmUp - swing * armSwing, leftArmIn, 0f);
        rightArm.localRotation = Quaternion.Euler(-rightArmUp + swing * armSwing, 0f, 0f);
        torso.localRotation = Quaternion.Euler(0f, swing * sway * 0.5f, rock * 0.4f);
        head.localRotation = Quaternion.Euler(0f, 0f, rock);
    }
}

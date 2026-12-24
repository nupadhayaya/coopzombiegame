using UnityEngine;

// The merchant. He stands in his stall and stares, and that's all he does. The shop
// decides who he watches, so everyone in the team sees him look at the same person.
public class Reaper : MonoBehaviour
{
    [SerializeField] Shop shop;
    [SerializeField] Transform head;
    [SerializeField] float turnTime = 0.55f;        // higher is slower
    [SerializeField] float farthestTurn = 105f;     // further than a neck should go
    [SerializeField] float farthestUp = 25f;
    [SerializeField] float farthestDown = 40f;

    Vector3 headPlace;
    float yaw;
    float pitch = 12f;
    float yawSpeed;
    float pitchSpeed;

    void Awake() => headPlace = head.localPosition;

    void LateUpdate()
    {
        // With nobody about, he looks down at his counter.
        float wantedYaw = 0f;
        float wantedPitch = 12f;

        Transform person = shop.Watching;
        if (person != null)
        {
            Vector3 face = person.position + Vector3.up * 0.6f;
            Vector3 way = Quaternion.Inverse(transform.rotation) * (face - head.position).normalized;
            wantedYaw = Mathf.Clamp(Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, -farthestTurn, farthestTurn);
            wantedPitch = Mathf.Clamp(-Mathf.Asin(way.y) * Mathf.Rad2Deg, -farthestUp, farthestDown);
        }

        // Not the short way round, or he'd spin through the back of his hood.
        yaw = Mathf.SmoothDamp(yaw, wantedYaw, ref yawSpeed, turnTime);
        pitch = Mathf.SmoothDamp(pitch, wantedPitch, ref pitchSpeed, turnTime);
        head.localRotation = Quaternion.Euler(pitch, yaw, 0f);
        head.localPosition = headPlace + Vector3.up * (Mathf.Sin(Time.time * 0.9f) * 0.006f);
    }
}

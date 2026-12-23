using UnityEngine;

// The pistol in the pieces that move. One is in your own hands, and one is in the hands
// of the character that everybody else sees.
public class PistolModel : MonoBehaviour
{
    public static readonly Vector3 InHand = new Vector3(-0.02f, -0.101f, 0.056f);   // from the wrist
    public static readonly Vector3 Muzzle = new Vector3(0f, 0.03f, 0.145f);
    public static readonly Vector3 Port = new Vector3(0.018f, 0.04f, 0.04f);        // where casings come out
    static readonly Vector3 MagazinePlace = new Vector3(0f, -0.005f, -0.046f);

    [SerializeField] Transform slide;
    [SerializeField] GameObject magazine;
    [SerializeField] float slideTravel = 0.034f;

    // back: 0 is closed, 1 is all the way back.
    public void Pose(float back, bool hasMagazine)
    {
        slide.localPosition = Vector3.back * (slideTravel * back);
        if (magazine.activeSelf != hasMagazine) magazine.SetActive(hasMagazine);
    }

    // While reloading, the new magazine slides in at the end.
    public void SlideMagazine(float outBy) => magazine.transform.localPosition = MagazinePlace + Quaternion.Euler(13f, 0f, 0f) * Vector3.down * outBy;

    public void Fire(Vector3 speed)
    {
        Effects.MuzzleFlash(transform.TransformPoint(Muzzle), transform.rotation);
        Effects.Casing(transform.TransformPoint(Port), transform.rotation, speed);
    }
}

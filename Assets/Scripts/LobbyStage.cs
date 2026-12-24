using Unity.Netcode;
using UnityEngine;

// The four people you see in the crew room, lined up in front of the van. They're
// borrowed from the Player prefab, so new outfits show up here by themselves. It has
// its own camera, and it's only for looks, so every machine does its own.
public class LobbyStage : MonoBehaviour
{
    [SerializeField] Vector3 place = new Vector3(4f, 0f, -4f);     // the middle of the line. They face the house.
    [SerializeField] float cameraDistance = 5.5f;
    [SerializeField] float metersOnScreen = 3.4f;                   // from the bottom of the screen to the top
    [SerializeField] Color lightColor = new Color(1f, 0.87f, 0.7f);
    [SerializeField] float lightStrength = 30f;

    readonly BodyLooks[] people = new BodyLooks[CrewRoom.Slots];
    readonly PistolModel[] pistols = new PistolModel[CrewRoom.Slots];
    readonly float[] arrivedAt = new float[CrewRoom.Slots];
    Camera view;
    GameObject stage;

    void LateUpdate()
    {
        bool open = CrewRoom.ShowsRoom;
        if (open && stage == null) SetUp();
        if (stage == null) return;
        if (stage.activeSelf != open) stage.SetActive(open);
        if (!open) return;

        float feetToMiddle = (RetroLobby.CardTop - 6f - RetroUI.H / 2f) / RetroUI.H * metersOnScreen;
        view.transform.position = place + new Vector3(0f, feetToMiddle, cameraDistance);
        view.fieldOfView = 2f * Mathf.Atan(metersOnScreen / 2f / cameraDistance) * Mathf.Rad2Deg;

        for (int i = 0; i < people.Length; i++)
        {
            bool here = i < CrewRoom.Instance.Count;
            if (people[i].gameObject.activeSelf != here)
            {
                people[i].gameObject.SetActive(here);
                arrivedAt[i] = Time.time;
            }
            if (here) Show(i, CrewRoom.Instance.At(i));
        }
    }

    void SetUp()
    {
        stage = new GameObject("Crew room stage");
        view = new GameObject("Camera").AddComponent<Camera>();
        view.transform.SetParent(stage.transform, false);
        view.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
        view.depth = 10f;
        view.nearClipPlane = 0.1f;

        Light lamp = new GameObject("Light").AddComponent<Light>();
        lamp.transform.SetParent(stage.transform, false);
        lamp.transform.position = place + new Vector3(0.9f, 2.3f, 3.9f);
        lamp.type = LightType.Point;
        lamp.range = 13f;
        lamp.color = lightColor;
        lamp.intensity = lightStrength;

        BodyLooks original = NetworkManager.Singleton.NetworkConfig.PlayerPrefab.GetComponentInChildren<BodyLooks>(true);
        for (int i = 0; i < people.Length; i++)
        {
            people[i] = Instantiate(original, stage.transform);
            pistols[i] = people[i].GetComponentInChildren<PistolModel>(true);
            people[i].gameObject.SetActive(false);
        }
    }

    void Show(int slot, CrewRoom.Member member)
    {
        BodyLooks person = people[slot];
        if (person.Look != member.Character)
        {
            person.Wear(member.Character);
            arrivedAt[slot] = Time.time;
        }

        // Right above their card, whatever the shape of the window.
        float across = (RetroLobby.SlotCenter(slot) - RetroUI.W / 2f) / RetroUI.H * metersOnScreen;
        person.transform.position = place + new Vector3(-across, 0f, 0f);
        float since = Time.time - arrivedAt[slot];
        float spin = 1f - BodyRig.Smooth(since / 0.35f);        // a quick turn when you change character
        person.transform.rotation = Quaternion.Euler(0f, across * 9f + spin * 160f, 0f);

        bool ready = member.Ready;
        Pose(person.Rig, member.Character, ready, Time.time + slot * 1.7f);
        person.Rig.Apply(person.Bones, since < 0.05f ? 1f : BodyRig.Ease(9f));
        if (pistols[slot] == null) return;
        if (pistols[slot].gameObject.activeSelf != ready) pistols[slot].gameObject.SetActive(ready);
        if (ready) pistols[slot].Pose(0f, true);
    }

    // Everyone stands their own way. When they're ready, the gun comes out.
    public static void Pose(BodyRig rig, int who, bool ready, float time)
    {
        float breath = Mathf.Sin(time * 1.7f);
        float sway = Mathf.Sin(time * 0.6f);
        bool twitchy = who == 5;
        float twitch = twitchy ? Mathf.PerlinNoise(time * 7f, 1.7f) - 0.5f : 0f;
        float glance = twitchy ? Mathf.Round(Mathf.PerlinNoise(time * 0.9f, 5.3f) * 4f - 2f) * 14f : sway * 5f;

        float slouch = who == 2 ? 13f : who == 4 ? 11f : who == 3 ? -7f : who == 5 ? 9f : 0f;
        float headDown = who == 2 ? 6f : who == 4 ? -6f : who == 3 ? 1f : 0f;
        float headTilt = who == 2 ? 11f : who == 1 ? -7f : 0f;
        float lean = who == 1 ? 0.05f : 0.012f * sway;
        if (ready) slouch *= 0.4f;

        rig.Hips(new Vector3(lean, 0.895f + breath * 0.003f, 0f), Quaternion.Euler(0f, 0f, lean * -90f));
        rig.Set(Bone.Torso, Quaternion.Euler(slouch + breath * 0.9f, twitch * 8f, lean * 60f));
        rig.Set(Bone.Head, Quaternion.Euler(headDown + twitch * 12f, glance, headTilt + twitch * 14f));
        rig.SetFromParent(Bone.Jaw, Quaternion.identity);
        for (int side = -1; side <= 1; side += 2)
            rig.Leg(side < 0 ? Bone.LegL : Bone.LegR, new Vector3(side * (who == 3 ? 0.17f : 0.12f), BodyRig.Ankle, side < 0 ? 0.05f : -0.05f),
                new Vector3(side * 0.25f, 0f, 1f), Quaternion.Euler(0f, side * 16f, 0f));

        Vector3 down = new Vector3(0.29f, 0.9f, 0.04f + slouch * 0.007f);
        Vector3 hip = new Vector3(0.21f, 0.98f, 0.06f);
        switch (who)
        {
            case 0:     // arms crossed
                Hand(rig, 1, new Vector3(-0.03f, 1.17f, 0.2f), new Vector3(0f, 1f, 0.2f));
                Hand(rig, -1, new Vector3(-0.02f, 1.1f, 0.25f), new Vector3(0f, 1f, 0.2f));
                break;
            case 1:     // a hand on her hip, and the other one mid-sentence
                Hand(rig, -1, hip, new Vector3(1f, 0f, 0.5f));
                Hand(rig, 1, new Vector3(0.34f, 1.19f + breath * 0.012f, 0.27f), new Vector3(0f, 1f, 0f));
                break;
            case 3:     // the hero
                Hand(rig, 1, hip, new Vector3(-1f, 0f, 0.4f));
                Hand(rig, -1, hip, new Vector3(1f, 0f, 0.4f));
                break;
            case 4:     // rubs his hands together
                float rub = Mathf.Sin(time * 5f) * 0.025f;
                Hand(rig, 1, new Vector3(0.05f, 1.06f + rub, 0.33f), new Vector3(-0.3f, 1f, 0f));
                Hand(rig, -1, new Vector3(0.05f, 1.06f - rub, 0.33f), new Vector3(0.3f, 1f, 0f));
                break;
            case 5:     // scratches his arm
                Hand(rig, 1, new Vector3(-0.09f, 1.12f + Mathf.Sin(time * 19f) * 0.03f, 0.2f), new Vector3(0f, 1f, 0.2f));
                Hand(rig, -1, new Vector3(0.24f, 0.97f, 0.17f), new Vector3(0.4f, 0.6f, 0.6f));
                break;
            default:
                Hand(rig, 1, down, new Vector3(-0.5f, 0f, 1f));
                Hand(rig, -1, down, new Vector3(0.5f, 0f, 1f));
                break;
        }
        if (!ready) return;

        // Gun up by the shoulder, pointing at the sky
        rig.Arm(Bone.ArmR, new Vector3(0.25f, 1.31f + breath * 0.005f, 0.3f), new Vector3(-0.2f, 1f, 0.2f), Quaternion.Euler(-76f, 0f, 0f) * Quaternion.Euler(-90f, 0f, 0f));
        if (who == 0 || who == 4 || who == 5) Hand(rig, -1, down, new Vector3(0.5f, 0f, 1f));
    }

    // out is measured away from the middle of the body, for either hand.
    static void Hand(BodyRig rig, int side, Vector3 out_, Vector3 inside)
    {
        Bone arm = side < 0 ? Bone.ArmL : Bone.ArmR;
        rig.Arm(arm, new Vector3(out_.x * side, out_.y, out_.z), inside, Quaternion.identity);
        rig.SetFromParent(arm + 2, Quaternion.identity);
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// The body you see on a crew member, a zombie or a corpse: one skeleton, dressed in one
// of several outfits. It also handles what gets shot off. CrewAnimator, ZombieAnimator
// and ZombieBody move it. It's only for looks, so every machine does its own.
public class BodyLooks : MonoBehaviour
{
    [Serializable]
    public class Outfit
    {
        public string name;
        public Material paint;
        public Mesh[] parts = new Mesh[BodyRig.Bones];      // in the order of Bone
    }

    // What a body can lose. These add up into one number that goes over the network.
    [Flags]
    public enum Lost { None = 0, ArmL = 1, ArmR = 2, LegL = 4, LegR = 8, Head = 16, Jaw = 32 }

    const int MostMarks = 10;

    [SerializeField] Transform[] bones;                     // in the order of Bone
    [SerializeField] Outfit[] outfits;

    [Header("What's left when something comes off (zombies)")]
    [SerializeField] Mesh armStump;
    [SerializeField] Mesh legStump;
    [SerializeField] Mesh neckStump;
    [SerializeField] Material stumpPaint;

    MeshRenderer[] skins;
    MeshFilter[] shapes;
    readonly List<GameObject> marks = new List<GameObject>();   // bullet wounds
    Lost lost;

    public readonly BodyRig Rig = new BodyRig();
    public Transform[] Bones => bones;
    public int Look { get; private set; } = -1;
    public int Outfits => outfits.Length;
    public Material PaintOf(int look) => outfits[look].paint;
    public Outfit Wearing => Look < 0 ? null : outfits[Look];
    public Lost Missing => lost;
    public float Girth { get; set; } = 1f;      // fat ones are easier to hit

    void Awake() => FindParts();

    void FindParts()
    {
        if (skins != null) return;
        skins = new MeshRenderer[bones.Length];
        shapes = new MeshFilter[bones.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            skins[i] = bones[i].GetComponent<MeshRenderer>();
            shapes[i] = bones[i].GetComponent<MeshFilter>();
            skins[i].enabled = false;
        }
    }

    public void Wear(int look)
    {
        if (outfits.Length == 0 || look < 0) return;
        FindParts();
        Look = look % outfits.Length;
        for (int i = 0; i < bones.Length; i++)
        {
            shapes[i].sharedMesh = outfits[Look].parts[i];
            skins[i].sharedMaterial = outfits[Look].paint;
            skins[i].enabled = shapes[i].sharedMesh != null && !IsGone((Bone)i);
        }
    }

    // You only see your own shadow.
    public void OnlyShadow()
    {
        foreach (Renderer part in GetComponentsInChildren<Renderer>(true)) part.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
    }

    public bool IsGone(Bone bone)
    {
        switch (bone)
        {
            case Bone.Jaw: return (lost & (Lost.Jaw | Lost.Head)) != 0;
            case Bone.Head: return (lost & Lost.Head) != 0;
            case Bone.ForeL: case Bone.HandL: return (lost & Lost.ArmL) != 0;
            case Bone.ForeR: case Bone.HandR: return (lost & Lost.ArmR) != 0;
            case Bone.ShinL: case Bone.FootL: return (lost & Lost.LegL) != 0;
            case Bone.ShinR: case Bone.FootR: return (lost & Lost.LegR) != 0;
            default: return false;
        }
    }

    // Takes parts off. Pieces only fly if you see it happen.
    public void Lose(Lost now, Vector3 direction, bool showIt)
    {
        FindParts();
        Lost fresh = now & ~lost;
        if (fresh == Lost.None) return;

        if (showIt)
        {
            if ((fresh & Lost.ArmL) != 0) Effects.FlyingLimb(this, Bone.ForeL, direction);
            if ((fresh & Lost.ArmR) != 0) Effects.FlyingLimb(this, Bone.ForeR, direction);
            if ((fresh & Lost.LegL) != 0) Effects.FlyingLimb(this, Bone.ShinL, direction);
            if ((fresh & Lost.LegR) != 0) Effects.FlyingLimb(this, Bone.ShinR, direction);
            if ((fresh & Lost.Jaw) != 0) Effects.Chunks(bones[(int)Bone.Jaw].position, direction, 4);
            if ((fresh & Lost.Head) != 0) Effects.HeadBurst(bones[(int)Bone.Head].TransformPoint(0f, 0.15f, 0f), direction);
        }

        lost |= now;
        for (int i = 0; i < bones.Length; i++)
        {
            if (!IsGone((Bone)i)) continue;
            skins[i].enabled = false;
            for (int m = marks.Count - 1; m >= 0; m--)
            {
                if (marks[m] == null || marks[m].transform.parent != bones[i]) continue;
                Destroy(marks[m]);
                marks.RemoveAt(m);
            }
        }

        if ((fresh & Lost.ArmL) != 0) Stump(Bone.ForeL, armStump);
        if ((fresh & Lost.ArmR) != 0) Stump(Bone.ForeR, armStump);
        if ((fresh & Lost.LegL) != 0) Stump(Bone.ShinL, legStump);
        if ((fresh & Lost.LegR) != 0) Stump(Bone.ShinR, legStump);
        if ((fresh & Lost.Head) != 0) Stump(Bone.Head, neckStump);
    }

    void Stump(Bone bone, Mesh shape)
    {
        if (shape == null) return;
        GameObject stump = new GameObject("Stump") { layer = gameObject.layer };
        stump.transform.SetParent(bones[(int)bone], false);
        stump.AddComponent<MeshFilter>().sharedMesh = shape;
        stump.AddComponent<MeshRenderer>().sharedMaterial = stumpPaint;
    }

    // Puts a wound on the skin where a bullet went in, and a bigger one where it came out.
    public void MarkWound(Bone bone, Vector3 point, Vector3 direction)
    {
        if (Look < 0 || IsGone(bone)) return;
        Transform part = bones[(int)bone];
        Vector3 from = part.InverseTransformPoint(point - direction * 0.4f);
        Vector3 back = part.InverseTransformPoint(point + direction * 0.6f);

        if (Surface(bone, from, back - from, out Vector3 spot, out Vector3 normal)) AddMark(part, spot, normal, false);
        bool thin = bone != Bone.Torso && bone != Bone.Hips;
        if (thin && Surface(bone, back, from - back, out spot, out normal)) AddMark(part, spot, normal, true);
    }

    // What's left of a Bloater.
    public void OpenBelly()
    {
        Transform torso = bones[(int)Bone.Torso];
        for (int i = 0; i < 3; i++)
        {
            Vector3 way = Quaternion.Euler(UnityEngine.Random.Range(-15f, 15f), (i - 1) * 34f, 0f) * Vector3.back;
            Vector3 from = new Vector3(0f, 0.17f, 0.1f) - way;
            if (!Surface(Bone.Torso, from, way * 1.5f, out Vector3 spot, out Vector3 normal)) continue;
            GameObject mark = Effects.Wound(torso, spot, normal, true);
            if (mark == null) return;
            mark.transform.localScale = Vector3.one * UnityEngine.Random.Range(0.26f, 0.36f);
            mark.transform.localPosition += normal * 0.02f;
            marks.Add(mark);
        }
    }

    void AddMark(Transform part, Vector3 spot, Vector3 normal, bool exit)
    {
        if (marks.Count >= MostMarks)
        {
            if (marks[0] != null) Destroy(marks[0]);
            marks.RemoveAt(0);
        }
        GameObject mark = Effects.Wound(part, spot, normal, exit);
        if (mark != null) marks.Add(mark);
    }

    // A corpse starts exactly as the zombie was: same pose, same wounds.
    public void TakeOver(BodyLooks from)
    {
        for (int i = 0; i < bones.Length; i++) bones[i].localRotation = from.bones[i].localRotation;
        bones[0].localPosition = from.bones[0].localPosition;
        foreach (GameObject mark in from.marks)
        {
            if (mark == null) continue;
            int bone = Array.IndexOf(from.bones, mark.transform.parent);
            if (bone < 0) continue;
            mark.transform.SetParent(bones[bone], false);
            marks.Add(mark);
        }
        from.marks.Clear();
    }

    // ---- Finding the exact spot on a model ----

    class Shape
    {
        public Vector3[] Points;
        public int[] Corners;
    }

    static readonly Dictionary<Mesh, Shape> Shapes = new Dictionary<Mesh, Shape>();

    bool Surface(Bone bone, Vector3 from, Vector3 along, out Vector3 spot, out Vector3 normal)
    {
        spot = normal = Vector3.zero;
        Mesh mesh = outfits[Look].parts[(int)bone];
        if (mesh == null || !mesh.isReadable) return false;
        if (!Shapes.TryGetValue(mesh, out Shape shape))
        {
            shape = new Shape { Points = mesh.vertices, Corners = mesh.triangles };
            Shapes[mesh] = shape;
        }

        float nearest = float.MaxValue;
        for (int i = 0; i < shape.Corners.Length; i += 3)
        {
            Vector3 a = shape.Points[shape.Corners[i]];
            Vector3 ab = shape.Points[shape.Corners[i + 1]] - a;
            Vector3 ac = shape.Points[shape.Corners[i + 2]] - a;
            Vector3 p = Vector3.Cross(along, ac);
            float d = Vector3.Dot(ab, p);
            if (Mathf.Abs(d) < 1e-9f) continue;
            Vector3 s = from - a;
            float u = Vector3.Dot(s, p) / d;
            if (u < 0f || u > 1f) continue;
            Vector3 q = Vector3.Cross(s, ab);
            float v = Vector3.Dot(along, q) / d;
            if (v < 0f || u + v > 1f) continue;
            float t = Vector3.Dot(ac, q) / d;
            if (t < 0f || t >= nearest) continue;
            nearest = t;
            spot = from + along * t;
            normal = Vector3.Cross(ab, ac).normalized;
        }
        if (nearest == float.MaxValue) return false;
        if (Vector3.Dot(normal, along) > 0f) normal = -normal;
        return true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetShapes() => Shapes.Clear();
}

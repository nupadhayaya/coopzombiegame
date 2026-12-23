using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Blood, wounds, flying limbs, bullet holes, shell casings and muzzle flashes. Every
// machine makes its own, so none of it uses the network. The pictures and models are
// on the Effects prefab in Assets/Resources, and it loads itself the first time it's needed.
public class Effects : MonoBehaviour
{
    [Header("How much")]
    [Tooltip("0 turns the blood off. Limbs still come off, just cleanly.")]
    [SerializeField, Range(0f, 2f)] float gore = 1f;
    [SerializeField] int mostSplats = 90;
    [SerializeField] int mostLimbs = 12;
    [SerializeField] float limbSeconds = 25f;

    [Header("Pictures")]
    [SerializeField] Material[] splats;
    [SerializeField] Material drop;
    [SerializeField] Material wound;
    [SerializeField] Material exitWound;
    [SerializeField] Material bulletHole;
    [SerializeField] Material flash;

    [Header("Models")]
    [SerializeField] Mesh chunk;
    [SerializeField] Material chunkPaint;
    [SerializeField] Mesh casing;
    [SerializeField] Material casingPaint;

    [Header("Sounds")]
    [SerializeField] AudioClip howl;
    [SerializeField] AudioClip pop;

    public enum Noise { Howl, Pop }

    static Effects instance;

    ParticleSystem drops, puffs, chunks, casings;
    readonly List<MeshRenderer> splatPool = new List<MeshRenderer>();
    readonly List<MeshRenderer> holePool = new List<MeshRenderer>();
    readonly List<GameObject> limbs = new List<GameObject>();
    int nextSplat, nextHole;
    Mesh square;
    Light flashLight;
    MeshRenderer flashPicture;
    float flashUntil;

    static Effects Get()
    {
        if (instance != null) return instance;
        Effects prefab = Resources.Load<Effects>("Effects");
        if (prefab == null) return null;
        instance = Instantiate(prefab);
        instance.name = "Effects";
        return instance;
    }

    void Awake()
    {
        square = new Mesh { name = "Square" };
        square.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) };
        square.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        square.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        square.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };

        drops = MakeParticles("Drops", drop, null, 1.3f);
        ParticleSystemRenderer look = drops.GetComponent<ParticleSystemRenderer>();
        look.renderMode = ParticleSystemRenderMode.Stretch;
        look.lengthScale = 1.2f;
        look.velocityScale = 0.05f;
        puffs = MakeParticles("Puffs", splats.Length > 0 ? splats[0] : drop, null, 0.4f);
        chunks = MakeParticles("Chunks", chunkPaint, chunk, 1.2f);
        casings = MakeParticles("Casings", casingPaint, casing, 1.1f);
    }

    ParticleSystem MakeParticles(string title, Material paint, Mesh shape, float weight)
    {
        GameObject holder = new GameObject(title);
        holder.transform.SetParent(transform, false);
        ParticleSystem system = holder.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = system.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = weight;
        main.maxParticles = 500;
        ParticleSystem.EmissionModule emission = system.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule source = system.shape;
        source.enabled = false;

        ParticleSystemRenderer look = holder.GetComponent<ParticleSystemRenderer>();
        look.sharedMaterial = paint;
        look.shadowCastingMode = ShadowCastingMode.Off;
        if (shape == null) return system;

        // Solid things bounce, then lie there.
        look.renderMode = ParticleSystemRenderMode.Mesh;
        look.mesh = shape;
        look.alignment = ParticleSystemRenderSpace.World;
        ParticleSystem.CollisionModule bounce = system.collision;
        bounce.enabled = true;
        bounce.type = ParticleSystemCollisionType.World;
        bounce.mode = ParticleSystemCollisionMode.Collision3D;
        bounce.collidesWith = GameLayers.World;
        bounce.bounce = 0.3f;
        bounce.dampen = 0.45f;
        bounce.radiusScale = 0.4f;
        return system;
    }

    void Update()
    {
        if (flashLight != null && flashLight.enabled && Time.time >= flashUntil)
        {
            flashLight.enabled = false;
            flashPicture.enabled = false;
        }
    }

    // ---- Blood ----

    // A bullet going into something with blood in it. force 1 is a pistol shot.
    public static void Blood(Vector3 point, Vector3 direction, float force)
    {
        Effects e = Get();
        if (e == null || e.gore <= 0f) return;
        force *= e.gore;

        // Most of it goes on through. A little comes back at you.
        for (int i = Mathf.RoundToInt(16f * force); i > 0; i--)
        {
            Vector3 way = (i % 4 == 0 ? -direction * 0.5f : direction) + Random.insideUnitSphere * 0.55f + Vector3.up * 0.25f;
            e.drops.Emit(new ParticleSystem.EmitParams
            {
                position = point + Random.insideUnitSphere * 0.03f,
                velocity = way * Random.Range(1f, 4.5f),
                startSize = Random.Range(0.012f, 0.035f),
                startLifetime = Random.Range(0.35f, 0.8f)
            }, 1);
        }
        for (int i = 0; i < 2; i++)
        {
            e.puffs.Emit(new ParticleSystem.EmitParams
            {
                position = point + direction * (0.06f * i),
                velocity = direction * Random.Range(0.4f, 1.4f),
                startSize = Random.Range(0.14f, 0.24f) * Mathf.Sqrt(force),
                startLifetime = Random.Range(0.06f, 0.12f),
                rotation = Random.Range(0f, 360f)
            }, 1);
        }

        // Then it lands on whatever is behind them, and on the floor.
        int splashes = Mathf.Clamp(Mathf.RoundToInt(2f * force), 1, 6);
        for (int i = 0; i < splashes; i++)
            e.Splash(point, direction + Random.insideUnitSphere * 0.3f, 3.2f, Random.Range(0.25f, 0.6f));
        e.Splash(point, Vector3.down + direction * 0.4f + Random.insideUnitSphere * 0.4f, 2.6f, Random.Range(0.2f, 0.45f));
    }

    // What drips off a wounded zombie as it walks.
    public static void Drip(Vector3 from)
    {
        Effects e = Get();
        if (e != null && e.gore > 0f) e.Splash(from, Vector3.down + Random.insideUnitSphere * 0.15f, 2f, Random.Range(0.1f, 0.24f));
    }

    void Splash(Vector3 from, Vector3 along, float reach, float size)
    {
        if (splats.Length == 0 || !Physics.Raycast(from, along, out RaycastHit hit, reach, GameLayers.World, QueryTriggerInteraction.Ignore)) return;
        if (hit.rigidbody != null || IsNetworked(hit.collider)) return;     // it might move, or be taken away
        Place(splatPool, ref nextSplat, mostSplats, splats[Random.Range(0, splats.Length)], hit.point, hit.normal, size, "Splat");
    }

    static bool IsNetworked(Collider thing) => thing.GetComponentInParent<Unity.Netcode.NetworkObject>() != null;

    // Uses the oldest one again when there are too many.
    void Place(List<MeshRenderer> pool, ref int next, int most, Material picture, Vector3 point, Vector3 normal, float size, string title)
    {
        MeshRenderer mark;
        if (pool.Count < most)
        {
            mark = MakeSquare(title, transform);
            pool.Add(mark);
        }
        else
        {
            next = (next + 1) % pool.Count;
            mark = pool[next];
        }
        mark.sharedMaterial = picture;
        mark.transform.SetPositionAndRotation(point + normal * Random.Range(0.006f, 0.014f),
            Quaternion.LookRotation(normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
        mark.transform.localScale = Vector3.one * size;
    }

    MeshRenderer MakeSquare(string title, Transform parent)
    {
        GameObject made = new GameObject(title);
        made.transform.SetParent(parent, false);
        made.AddComponent<MeshFilter>().sharedMesh = square;
        MeshRenderer picture = made.AddComponent<MeshRenderer>();
        picture.shadowCastingMode = ShadowCastingMode.Off;
        return picture;
    }

    // Sticks to the body part, so it moves with it. spot and normal are measured from the part.
    public static GameObject Wound(Transform part, Vector3 spot, Vector3 normal, bool exit)
    {
        Effects e = Get();
        if (e == null || e.gore <= 0f) return null;
        MeshRenderer mark = e.MakeSquare("Wound", part);
        mark.gameObject.layer = part.gameObject.layer;
        mark.sharedMaterial = exit ? e.exitWound : e.wound;
        mark.transform.localPosition = spot + normal * Random.Range(0.004f, 0.009f);
        mark.transform.localRotation = Quaternion.LookRotation(normal) * Quaternion.Euler(0f, 0f, exit ? Random.Range(0f, 360f) : Random.Range(-20f, 20f));
        mark.transform.localScale = Vector3.one * (exit ? Random.Range(0.1f, 0.13f) : Random.Range(0.085f, 0.11f));
        return mark.gameObject;
    }

    // Louder the closer it is.
    public static void Sound(Noise noise, Vector3 from)
    {
        Effects e = Get();
        AudioClip clip = e == null ? null : noise == Noise.Howl ? e.howl : e.pop;
        if (clip == null) return;
        GameObject holder = new GameObject("Sound");
        holder.transform.position = from;
        AudioSource source = holder.AddComponent<AudioSource>();
        source.clip = clip;
        source.spatialBlend = 1f;
        source.minDistance = noise == Noise.Howl ? 7f : 4f;
        source.maxDistance = 60f;
        source.dopplerLevel = 0f;
        source.pitch = Random.Range(0.92f, 1.08f);
        source.Play();
        Destroy(holder, clip.length / source.pitch + 0.2f);
    }

    // ---- Pieces ----

    // A Bloater going off.
    public static void Burst(Vector3 point)
    {
        for (int i = 0; i < 6; i++) Blood(point, Quaternion.Euler(0f, i * 60f, 0f) * new Vector3(0f, 0.25f, 1f), 1.8f);
        Blood(point, Vector3.up, 2.5f);
        Chunks(point, Vector3.up, 22);
        Sound(Noise.Pop, point);
    }

    public static void Chunks(Vector3 point, Vector3 direction, int count)
    {
        Effects e = Get();
        if (e == null || e.gore <= 0f) return;
        for (int i = Mathf.RoundToInt(count * e.gore); i > 0; i--)
        {
            e.chunks.Emit(new ParticleSystem.EmitParams
            {
                position = point + Random.insideUnitSphere * 0.07f,
                velocity = direction * Random.Range(0.5f, 3f) + Random.insideUnitSphere * 1.8f + Vector3.up * Random.Range(0.5f, 2.5f),
                startSize = Random.Range(0.35f, 1f),
                startLifetime = Random.Range(5f, 9f),
                rotation3D = Random.insideUnitSphere * 180f,
                angularVelocity3D = Random.insideUnitSphere * 300f
            }, 1);
        }
    }

    public static void HeadBurst(Vector3 point, Vector3 direction)
    {
        Blood(point, direction, 2.6f);
        Blood(point, Vector3.up, 1.2f);
        Chunks(point, direction, 9);
    }

    // The part of the body from first down comes off and lands somewhere.
    public static void FlyingLimb(BodyLooks body, Bone first, Vector3 direction)
    {
        Effects e = Get();
        if (e == null) return;
        Transform part = body.Bones[(int)first];
        GameObject limb = Instantiate(part.gameObject, part.position, part.rotation);
        limb.name = "Limb";
        foreach (Transform piece in limb.GetComponentsInChildren<Transform>(true)) piece.gameObject.layer = 2;

        CapsuleCollider solid = limb.AddComponent<CapsuleCollider>();
        solid.center = new Vector3(0f, -0.18f, 0f);
        solid.height = 0.42f;
        solid.radius = 0.05f;
        solid.excludeLayers = (1 << GameLayers.Player) | (1 << GameLayers.Zombie) | (1 << GameLayers.Body);     // nobody trips on it
        Rigidbody mass = limb.AddComponent<Rigidbody>();
        mass.mass = 3f;
        mass.linearVelocity = direction * Random.Range(1.5f, 3f) + Vector3.up * Random.Range(1.5f, 2.8f) + Random.insideUnitSphere;
        mass.angularVelocity = Random.insideUnitSphere * 12f;

        Blood(part.position, direction, 1.6f);
        Chunks(part.position, direction, 3);
        Destroy(limb, e.limbSeconds);
        e.limbs.RemoveAll(l => l == null);
        e.limbs.Add(limb);
        if (e.limbs.Count <= e.mostLimbs) return;
        Destroy(e.limbs[0]);
        e.limbs.RemoveAt(0);
    }

    // ---- Guns ----

    public static void BulletHole(RaycastHit hit)
    {
        Effects e = Get();
        if (e == null || hit.rigidbody != null || IsNetworked(hit.collider)) return;
        e.Place(e.holePool, ref e.nextHole, 40, e.bulletHole, hit.point, hit.normal, Random.Range(0.07f, 0.1f), "Bullet hole");
    }

    public static void Casing(Vector3 point, Quaternion gun, Vector3 speed)
    {
        Effects e = Get();
        if (e == null) return;
        e.casings.Emit(new ParticleSystem.EmitParams
        {
            position = point,
            velocity = speed + gun * new Vector3(Random.Range(1.1f, 1.8f), Random.Range(1.2f, 1.9f), Random.Range(-0.5f, 0.2f)),
            startSize = 1f,
            startLifetime = 8f,
            rotation3D = Random.insideUnitSphere * 180f,
            angularVelocity3D = Random.insideUnitSphere * 900f
        }, 1);
    }

    public static void MuzzleFlash(Vector3 point, Quaternion gun)
    {
        Effects e = Get();
        if (e == null) return;
        if (e.flashLight == null)
        {
            e.flashPicture = e.MakeSquare("Muzzle flash", e.transform);
            e.flashPicture.sharedMaterial = e.flash;
            e.flashLight = new GameObject("Muzzle light").AddComponent<Light>();
            e.flashLight.transform.SetParent(e.transform, false);
            e.flashLight.type = LightType.Point;
            e.flashLight.color = new Color(1f, 0.72f, 0.36f);
            e.flashLight.range = 7f;
            e.flashLight.intensity = 9f;
        }
        e.flashPicture.transform.SetPositionAndRotation(point + gun * Vector3.forward * 0.05f, gun * Quaternion.Euler(0f, 180f, Random.Range(0f, 360f)));
        e.flashPicture.transform.localScale = Vector3.one * Random.Range(0.14f, 0.22f);
        e.flashLight.transform.position = point + gun * Vector3.forward * 0.15f;
        e.flashPicture.enabled = e.flashLight.enabled = true;
        e.flashUntil = Time.time + 0.045f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetInstance() => instance = null;
}

using System.Collections.Generic;
using UnityEngine;

// Blood on the screen when you're hit, and red edges when you're badly hurt.
// PlayerHealth adds this by itself, only for your own player.
public class DamageScreen : MonoBehaviour
{
    [Header("Blood when you're hit")]
    [SerializeField, Range(0f, 1f)] float bloodStrength = 0.5f;     // how solid a fresh splat is
    [SerializeField] float bloodSeconds = 3f;
    [SerializeField] int damagePerSplat = 5;                        // a bigger hit leaves more blood
    [SerializeField] int mostSplats = 14;

    [Header("Red edges when you're badly hurt")]
    [SerializeField, Range(0f, 1f)] float edgeStrength = 0.4f;
    [SerializeField] float heartbeat = 5.5f;

    struct Splat
    {
        public int picture;
        public Vector2 place;       // 0 to 1 across the screen
        public float size;          // share of the screen height
        public float turn;
        public float bornAt;
    }

    const int Pictures = 4;
    static readonly Texture2D[] blood = new Texture2D[Pictures];
    static Texture2D edges;

    readonly List<Splat> splats = new List<Splat>();
    PlayerHealth health;
    float flash;        // a quick red flash with each hit
    float died;

    void Awake()
    {
        health = GetComponent<PlayerHealth>();
        for (int i = 0; i < Pictures; i++)
            if (blood[i] == null) blood[i] = PaintSplat(i + 3);
        if (edges == null) edges = PaintEdges();
    }

    public void Hit(int damage)
    {
        flash = 1f;
        int count = Mathf.Clamp(damage / Mathf.Max(1, damagePerSplat), 1, 5);
        for (int i = 0; i < count; i++)
        {
            if (splats.Count >= mostSplats) splats.RemoveAt(0);
            splats.Add(new Splat
            {
                picture = Random.Range(0, Pictures),
                place = NearTheEdge(),
                size = Random.Range(0.18f, 0.42f),
                turn = Random.Range(0f, 360f),
                bornAt = Time.time,
            });
        }
    }

    public void Died()
    {
        splats.Clear();
        flash = 0f;
        died = 1f;
    }

    // Never in the middle, so you can still see what's hitting you.
    static Vector2 NearTheEdge()
    {
        float along = Random.value;
        float depth = Random.Range(0.02f, 0.2f);
        switch (Random.Range(0, 4))
        {
            case 0: return new Vector2(along, depth);
            case 1: return new Vector2(along, 1f - depth);
            case 2: return new Vector2(depth, along);
            default: return new Vector2(1f - depth, along);
        }
    }

    void Update()
    {
        flash = Mathf.MoveTowards(flash, 0f, 4f * Time.deltaTime);
        died = Mathf.MoveTowards(died, 0f, 0.8f * Time.deltaTime);
        splats.RemoveAll(s => Time.time - s.bornAt > bloodSeconds);
    }

    void OnGUI()
    {
        GUI.depth = 10;     // behind the rest of the screen text
        if (Event.current.type != EventType.Repaint) return;
        if (!health.IsSpawned || !health.IsOwner) return;

        Rect screen = new Rect(0f, 0f, Screen.width, Screen.height);

        // The edges beat like a heart, faster the closer you are to death.
        float hurt = health.Hurt;
        float beat = 0.75f + 0.25f * Mathf.Sin(Time.time * heartbeat * (0.6f + hurt));
        float edge = Mathf.Max(edgeStrength * hurt * beat, flash * 0.35f);
        if (edge > 0.01f)
        {
            GUI.color = new Color(0.45f, 0.02f, 0.02f, edge);
            GUI.DrawTexture(screen, edges);
        }

        foreach (Splat splat in splats)
        {
            float age = (Time.time - splat.bornAt) / bloodSeconds;
            float solid = bloodStrength * (1f - age * age);     // holds, then fades
            float size = splat.size * Screen.height;
            Vector2 middle = new Vector2(splat.place.x * Screen.width, splat.place.y * Screen.height);

            Matrix4x4 before = GUI.matrix;
            GUIUtility.RotateAroundPivot(splat.turn, middle);
            GUI.color = new Color(1f, 1f, 1f, solid);
            GUI.DrawTexture(new Rect(middle.x - size / 2f, middle.y - size / 2f, size, size), blood[splat.picture]);
            GUI.matrix = before;
        }

        if (died > 0f)
        {
            GUI.color = new Color(0.25f, 0f, 0f, died);
            GUI.DrawTexture(screen, Texture2D.whiteTexture);
        }
        GUI.color = Color.white;
    }

    // Chunky pixels, to match the rest of the game.
    static Texture2D PaintSplat(int seed)
    {
        const int size = 48;
        var random = new System.Random(seed);
        System.Func<float, float, float> Next = (low, high) => low + (high - low) * (float)random.NextDouble();

        // One ragged blob, with drops thrown out around it.
        float wobbleA = Next(0f, 6f), wobbleB = Next(0f, 6f);
        var drops = new List<Vector4>();    // x, y, radius, and how stretched it is
        for (int i = 0; i < 20; i++)
        {
            float angle = Next(0f, Mathf.PI * 2f), far = Next(9f, 22f);
            drops.Add(new Vector4(Mathf.Cos(angle) * far, Mathf.Sin(angle) * far, Next(0.7f, 2.6f) * (1.3f - far / 30f), angle));
        }

        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - size / 2f + 0.5f, dy = y - size / 2f + 0.5f;
                float angle = Mathf.Atan2(dy, dx), far = Mathf.Sqrt(dx * dx + dy * dy);
                float edge = 8f + 2.2f * Mathf.Sin(angle * 3f + wobbleA) + 1.8f * Mathf.Sin(angle * 7f + wobbleB)
                    + 1.2f * Mathf.Sin(angle * 13f + wobbleA * 2f);
                float inside = edge - far;

                foreach (Vector4 drop in drops)
                {
                    float ox = dx - drop.x, oy = dy - drop.y;
                    float along = ox * Mathf.Cos(drop.w) + oy * Mathf.Sin(drop.w);
                    float across = -ox * Mathf.Sin(drop.w) + oy * Mathf.Cos(drop.w);
                    inside = Mathf.Max(inside, drop.z - Mathf.Sqrt(along * along * 0.3f + across * across));
                }

                if (inside <= 0f) continue;
                bool rim = inside < 1.2f;
                pixels[y * size + x] = rim ? new Color32(70, 4, 4, 200) : new Color32(120, 10, 8, 255);
            }
        }
        return Finish(pixels, size, size, FilterMode.Point);
    }

    static Texture2D PaintEdges()
    {
        const int width = 64, height = 36;
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float dx = Mathf.Abs((x + 0.5f) / width * 2f - 1f), dy = Mathf.Abs((y + 0.5f) / height * 2f - 1f);
                float edge = Mathf.InverseLerp(0.62f, 1.3f, Mathf.Sqrt(dx * dx + dy * dy));
                pixels[y * width + x] = new Color32(255, 255, 255, (byte)(255f * edge));
            }
        }
        return Finish(pixels, width, height, FilterMode.Bilinear);
    }

    static Texture2D Finish(Color32[] pixels, int width, int height, FilterMode filter)
    {
        var picture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            filterMode = filter,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
        };
        picture.SetPixels32(pixels);
        picture.Apply();
        return picture;
    }
}

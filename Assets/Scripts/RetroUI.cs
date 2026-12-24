using System.Collections.Generic;
using UnityEngine;

// The drawing kit for all menus and screen text: a pixel font, dark panels, keycaps and
// bars. Sizes are in "old TV" pixels and scale up by whole numbers, so everything stays
// crisp. The pictures and fonts are in Assets/Resources/UI.
public static class RetroUI
{
    public static readonly Color Amber = new Color(1f, 0.72f, 0.28f);
    public static readonly Color Bone = new Color(0.9f, 0.85f, 0.73f);
    public static readonly Color Dim = new Color(0.56f, 0.5f, 0.42f);
    public static readonly Color Green = new Color(0.45f, 0.86f, 0.4f);
    public static readonly Color Yellow = new Color(0.98f, 0.82f, 0.25f);
    public static readonly Color Red = new Color(0.9f, 0.2f, 0.15f);
    public static readonly Color Ink = new Color(0.16f, 0.12f, 0.1f);
    static readonly Color Dark = new Color(0.055f, 0.048f, 0.045f, 0.86f);

    const int Body = 16;        // the thin terminal font looks best at 16, 32, 48
    const int Heavy = 8;        // the chunky one at 8, 16, 24

    public static float Scale { get; private set; } = 1f;
    public static float W { get; private set; } = 960f;
    public static float H { get; private set; } = 540f;

    static readonly Dictionary<string, Texture2D> pictures = new Dictionary<string, Texture2D>();
    static GUIStyle thin, heavy;
    static int promptFrame = -1;
    static EventType promptEvent;
    static float promptY;

    static bool Painting => Event.current.type == EventType.Repaint;

    // Call this first in every OnGUI.
    public static void Begin()
    {
        // Whole numbers keep it crisp. In a tiny window it shrinks instead, so nothing overlaps.
        float room = Mathf.Min(Screen.width / 800f, Screen.height / 450f);
        Scale = room >= 1f ? Mathf.Clamp(Mathf.Round(Screen.height / 540f), 1f, Mathf.Floor(room)) : Mathf.Max(0.375f, Mathf.Floor(room * 8f) / 8f);
        W = Screen.width / Scale;
        H = Screen.height / Scale;
        if (thin != null && thin.font != null) return;
        thin = MakeStyle("VT323");
        heavy = MakeStyle("PressStart2P");
    }

    static GUIStyle MakeStyle(string font)
    {
        GUIStyle style = new GUIStyle { font = Resources.Load<Font>("UI/" + font), clipping = TextClipping.Overflow, richText = false };
        style.normal.textColor = Color.white;
        return style;
    }

    static Rect Real(Rect r) => new Rect(Mathf.Round(r.x) * Scale, Mathf.Round(r.y) * Scale, Mathf.Round(r.width) * Scale, Mathf.Round(r.height) * Scale);

    // ---- Shapes and pictures ----

    public static void Fill(Rect r, Color color)
    {
        if (!Painting || r.width <= 0f || r.height <= 0f) return;
        GUI.color = color;
        GUI.DrawTexture(Real(r), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    static Texture2D Get(string name)
    {
        if (pictures.TryGetValue(name, out Texture2D picture) && picture != null) return picture;
        picture = Resources.Load<Texture2D>(name);
        if (picture != null) picture.filterMode = FilterMode.Point;
        pictures[name] = picture;
        return picture;
    }

    public static void Picture(string name, Rect r, Color color)
    {
        if (!Painting) return;
        Texture2D picture = Get("UI/" + name);
        if (picture == null) return;
        GUI.color = color;
        GUI.DrawTexture(Real(r), picture);
        GUI.color = Color.white;
    }

    // At its own size.
    public static void Icon(string name, float x, float y, float size = 1f)
    {
        Texture2D picture = Get("UI/" + name);
        if (picture != null) Picture(name, new Rect(x, y, picture.width * size, picture.height * size), Color.white);
    }

    // Repeats a picture instead of stretching it.
    public static void Tile(string name, Rect r, Color color, float slide = 0f)
    {
        if (!Painting) return;
        Texture2D picture = Get("UI/" + name);
        if (picture == null) return;
        picture.wrapMode = TextureWrapMode.Repeat;
        GUI.color = color;
        GUI.DrawTextureWithTexCoords(Real(r), picture, new Rect(slide, slide * 1.7f, r.width / picture.width, r.height / picture.height));
        GUI.color = Color.white;
    }

    public static void Face(int character, Rect r, Color color)
    {
        if (!Painting) return;
        Texture2D face = Get("Faces/Crew" + (character + 1));
        if (face == null) return;
        GUI.color = color;
        GUI.DrawTexture(Real(r), face);
        GUI.color = Color.white;
    }

    // A dark metal plate. The title sits in a strip at the top.
    public static void Panel(Rect r, string title = null)
    {
        Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), new Color(0f, 0f, 0f, 0.55f));
        Fill(r, Dark);
        Color light = new Color(0.45f, 0.4f, 0.34f), shade = new Color(0.2f, 0.17f, 0.15f);
        Fill(new Rect(r.x, r.y, r.width, 1), light);
        Fill(new Rect(r.x, r.y, 1, r.height), light);
        Fill(new Rect(r.x, r.yMax - 1, r.width, 1), shade);
        Fill(new Rect(r.xMax - 1, r.y, 1, r.height), shade);
        if (title == null) return;
        Fill(new Rect(r.x + 1, r.y + 1, r.width - 2, 13), new Color(0.75f, 0.5f, 0.14f));
        Words(title, new Rect(r.x + 6, r.y + 4, r.width - 12, 8), Ink, TextAnchor.UpperLeft, 1, true, false);
    }

    // ---- Words ----

    static GUIStyle Style(int size, bool chunky, TextAnchor place, bool wrap)
    {
        GUIStyle style = chunky ? heavy : thin;
        style.fontSize = Mathf.RoundToInt((chunky ? Heavy : Body) * size * Scale);
        style.alignment = place;
        style.wordWrap = wrap;
        return style;
    }

    public static void Words(string text, Rect r, Color color, TextAnchor place = TextAnchor.UpperLeft, int size = 1, bool chunky = false, bool shadow = true, bool wrap = false)
    {
        if (!Painting || string.IsNullOrEmpty(text)) return;
        GUIStyle style = Style(size, chunky, place, wrap);
        Rect real = Real(r);
        if (shadow)
        {
            GUI.color = new Color(0f, 0f, 0f, color.a * 0.85f);
            GUI.Label(new Rect(real.x + Scale * size, real.y + Scale * size, real.width, real.height), text, style);
        }
        GUI.color = color;
        GUI.Label(real, text, style);
        GUI.color = Color.white;
    }

    public static float WidthOf(string text, int size = 1, bool chunky = false)
    {
        return Style(size, chunky, TextAnchor.UpperLeft, false).CalcSize(new GUIContent(text)).x / Scale;
    }

    public static float HeightOf(string text, float width)
    {
        return Style(1, false, TextAnchor.UpperLeft, true).CalcHeight(new GUIContent(text), width * Scale) / Scale;
    }

    // Anything in [square brackets] is drawn as a key on a keyboard.
    public static float KeyWords(string text, float x, float y, Color color, bool measureOnly = false)
    {
        float start = x;
        int at = 0;
        while (at < text.Length)
        {
            int open = text.IndexOf('[', at);
            int close = open < 0 ? -1 : text.IndexOf(']', open);
            string plain = close < 0 ? text.Substring(at) : text.Substring(at, open - at);
            if (plain.Length > 0)
            {
                if (!measureOnly) Words(plain, new Rect(x, y, 600, 16), color);
                x += WidthOf(plain);
            }
            if (close < 0) break;

            string key = text.Substring(open + 1, close - open - 1);
            float width = Mathf.Max(15f, WidthOf(key) + 8f);
            if (!measureOnly)
            {
                Fill(new Rect(x, y, width, 17), Color.black);
                Fill(new Rect(x + 1, y + 1, width - 2, 13), Bone);
                Fill(new Rect(x + 1, y + 13, width - 2, 3), Dim);
                Words(key, new Rect(x, y - 1, width + 1, 16), Ink, TextAnchor.UpperCenter, 1, false, false);
            }
            x += width + 1f;
            at = close + 1;
        }
        return x - start;
    }

    // What you can do right now. Several at once stack down the screen by themselves.
    public static void Prompt(string text, Color color, float progress = 0f)
    {
        if (promptFrame != Time.frameCount || promptEvent != Event.current.type)
        {
            promptFrame = Time.frameCount;
            promptEvent = Event.current.type;
            promptY = Mathf.Round(H * 0.6f);
        }
        foreach (string line in text.Split('\n'))
        {
            float width = KeyWords(line, 0f, 0f, color, true);
            float x = Mathf.Round((W - width) / 2f);
            Fill(new Rect(x - 8, promptY - 2, width + 16, 21), new Color(0f, 0f, 0f, 0.62f));
            KeyWords(line, x, promptY, color);
            promptY += 21f;
        }
        if (progress > 0f)
        {
            Blocks(new Rect(W / 2f - 80, promptY + 2, 160, 8), progress, 20, color);
            promptY += 14f;
        }
        promptY += 4f;
    }

    // A bar made of blocks.
    public static void Blocks(Rect r, float share, int count, Color color)
    {
        Fill(new Rect(r.x - 1, r.y - 1, r.width + 1, r.height + 2), new Color(0f, 0f, 0f, 0.75f));
        float step = r.width / count;
        int full = Mathf.CeilToInt(Mathf.Clamp01(share) * count - 0.001f);
        for (int i = 0; i < count; i++)
            Fill(new Rect(r.x + i * step, r.y, step - 1f, r.height), i < full ? color : new Color(color.r, color.g, color.b, 0.13f));
    }

    // A label stuck to a place in the world. spot is from WorldToScreenPoint.
    public static void Marker(Vector3 spot, string text, Color color)
    {
        if (spot.z <= 0f) return;
        float width = WidthOf(text) + 10f;
        float x = Mathf.Clamp(spot.x / Scale, width / 2f + 4f, W - width / 2f - 4f);
        float y = Mathf.Clamp((Screen.height - spot.y) / Scale, 24f, H - 14f);
        Fill(new Rect(x - width / 2f, y - 22, width, 16), new Color(0f, 0f, 0f, 0.6f));
        Words(text, new Rect(x - width / 2f, y - 23, width, 16), color, TextAnchor.UpperCenter);
        Picture("Diamond", new Rect(x - 4, y - 3, 8, 8), color);
    }

    // ---- Things to click ----

    public static bool Hover(Rect r) => GUI.enabled && Real(r).Contains(Event.current.mousePosition);

    public static bool Click(Rect r) => GUI.Button(Real(r), GUIContent.none, GUIStyle.none);

    // A line in a menu. The one under the mouse lights up.
    public static bool Choice(Rect r, string text)
    {
        bool hover = Hover(r);
        if (hover) Fill(r, Amber);
        Color color = !GUI.enabled ? Dim : hover ? Ink : Bone;
        if (hover && Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.35f) Words(">", new Rect(r.x + 6, r.y + (r.height - 8) / 2f, 10, 8), Ink, TextAnchor.UpperLeft, 1, true, false);
        Words(text, new Rect(r.x + 20, r.y + (r.height - 8) / 2f, r.width - 24, 8), color, TextAnchor.UpperLeft, 1, true, !hover);
        return Click(r);
    }

    public static string TypeIn(Rect r, string text, int most)
    {
        Fill(r, Color.black);
        Fill(new Rect(r.x, r.yMax - 1, r.width, 1), Amber);
        GUIStyle style = Style(1, true, TextAnchor.MiddleLeft, false);
        Color cursor = GUI.skin.settings.cursorColor;
        GUI.skin.settings.cursorColor = Amber;
        GUI.color = Amber;
        text = GUI.TextField(Real(new Rect(r.x + 6, r.y, r.width - 12, r.height)), text, most, style);
        GUI.color = Color.white;
        GUI.skin.settings.cursorColor = cursor;
        return text;
    }

    // ---- The whole screen ----

    // An old television: darker corners, lines, and a bit of static.
    public static void Television(float darkness)
    {
        Rect all = new Rect(0, 0, Mathf.Ceil(W) + 1, Mathf.Ceil(H) + 1);
        Fill(all, new Color(0.03f, 0.022f, 0.02f, darkness));
        Tile("Static", all, new Color(1f, 1f, 1f, 0.035f), Mathf.Floor(Time.unscaledTime * 14f) * 0.37f);
        Picture("Vignette", all, new Color(1f, 1f, 1f, 0.9f));
    }

    public static void Lines() => Tile("Scanlines", new Rect(0, 0, Mathf.Ceil(W) + 1, Mathf.Ceil(H) + 1), new Color(1f, 1f, 1f, 0.13f));

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetArt()
    {
        pictures.Clear();
        thin = heavy = null;
        promptFrame = -1;
    }
}

using UnityEngine;

// What's on screen while you play. Each script calls the piece that shows its numbers.
public static class RetroHud
{
    // Bottom left: your face, your heartbeat, your stamina and your planks.
    public static void Vitals(int character, string name, float share, string state, float beat, float flash, float stamina, bool tired, int planks, int mostPlanks)
    {
        Rect box = new Rect(12, RetroUI.H - 88, 226, 76);
        RetroUI.Panel(box);

        // The face gets bloodier as you do, like it used to in 1993.
        Rect face = new Rect(box.x + 5, box.y + 5, 66, 66);
        RetroUI.Fill(face, new Color(0.17f, 0.14f, 0.12f));
        RetroUI.Face(character, face, Color.Lerp(new Color(0.75f, 0.45f, 0.42f), Color.white, share * 1.4f));
        int hurt = share > 0.75f ? 0 : share > 0.5f ? 1 : share > 0.25f ? 2 : 3;
        if (hurt > 0) RetroUI.Picture("Hurt" + hurt, face, Color.white);
        if (beat <= 0f) RetroUI.Tile("Static", face, new Color(1f, 1f, 1f, 0.6f), Mathf.Floor(Time.time * 18f) * 0.31f);
        RetroUI.Fill(face, new Color(1f, 0.15f, 0.1f, flash * 0.6f));

        float x = face.xMax + 7;
        RetroUI.Words(Short(name, 138f), new Rect(x, box.y + 2, 140, 16), RetroUI.Amber);

        Color health = share > 0.6f ? RetroUI.Green : share > 0.3f ? RetroUI.Yellow : RetroUI.Red;
        Rect screen = new Rect(x, box.y + 20, 142, 30);
        RetroUI.Fill(screen, new Color(0.02f, 0.05f, 0.03f));
        for (int i = 1; i < 6; i++) RetroUI.Fill(new Rect(screen.x + i * 24, screen.y, 1, screen.height), new Color(health.r, health.g, health.b, 0.1f));
        Heartbeat(new Rect(screen.x + 1, screen.y, 80, screen.height), health, beat, share);
        RetroUI.Words(state, new Rect(screen.x + 80, screen.y + 11, 59, 8), health, TextAnchor.UpperRight, 1, true, false);

        bool blink = tired && Mathf.Repeat(Time.time, 0.4f) < 0.2f;
        RetroUI.Icon("Boot", x, box.y + 57);
        RetroUI.Blocks(new Rect(x + 16, box.y + 59, 126, 6), stamina, 18, tired ? blink ? RetroUI.Red : RetroUI.Dim : RetroUI.Bone);

        if (mostPlanks <= 0) return;
        Rect wood = new Rect(box.xMax + 8, box.yMax - 24, 62, 24);
        RetroUI.Panel(wood);
        RetroUI.Icon("Plank", wood.x + 5, wood.y + 7);
        RetroUI.Words(planks + "/" + mostPlanks, new Rect(wood.x, wood.y + 4, wood.width - 6, 16), planks > 0 ? RetroUI.Bone : RetroUI.Dim, TextAnchor.UpperRight);
    }

    static string Short(string name, float room)
    {
        while (name.Length > 3 && RetroUI.WidthOf(name) > room)
        {
            int space = name.LastIndexOf(' ');
            name = space > 3 ? name.Substring(0, space) : name.Substring(0, name.Length - 1);
        }
        return name;
    }

    // Sweeps across like a hospital monitor. It runs faster the worse off you are, and goes flat when you die.
    static void Heartbeat(Rect r, Color color, float beat, float share)
    {
        int width = (int)r.width;
        int head = (int)(Mathf.Repeat(Time.time * 0.55f, 1f) * width);
        float last = Pulse(0f, beat, share);
        for (int i = 1; i < width; i++)
        {
            float now = Pulse(i / (float)width, beat, share);
            float age = Mathf.Repeat(head - i, width) / width;      // 0 is freshly drawn
            float top = Mathf.Min(last, now), bottom = Mathf.Max(last, now);
            last = now;
            if (age > 0.93f) continue;
            RetroUI.Fill(new Rect(r.x + i, r.center.y + top * 13f, 1, Mathf.Max(1f, (bottom - top) * 13f)), new Color(color.r, color.g, color.b, 1f - age * 0.85f));
        }
        RetroUI.Fill(new Rect(r.x + head, r.center.y + Pulse(head / (float)width, beat, share) * 13f - 1f, 2, 2), Color.white);
    }

    static float Pulse(float x, float beat, float share)
    {
        if (beat <= 0f) return 0f;
        float t = Mathf.Repeat(x * beat, 1f);
        if (t < 0.12f) return -0.16f * Mathf.Sin(t / 0.12f * Mathf.PI);
        if (t < 0.2f) return 0f;
        if (t < 0.24f) return 0.2f * (t - 0.2f) / 0.04f;
        if (t < 0.31f) return Mathf.Lerp(0.2f, -0.95f, (t - 0.24f) / 0.07f);
        if (t < 0.39f) return Mathf.Lerp(-0.95f, 0.55f, (t - 0.31f) / 0.08f);
        if (t < 0.44f) return Mathf.Lerp(0.55f, 0f, (t - 0.39f) / 0.05f);
        return t > 0.55f && t < 0.75f ? -0.24f * Mathf.Sin((t - 0.55f) / 0.2f * Mathf.PI) : 0f;
    }

    // Bottom right: one picture for every bullet in the gun.
    public static void Ammo(int loaded, int magazine, int spare, float reload)
    {
        float width = Mathf.Max(magazine * 9f + 14f, 122f);
        Rect box = new Rect(RetroUI.W - width - 12, RetroUI.H - 66, width, 54);
        RetroUI.Panel(box);

        bool empty = loaded == 0 && spare == 0;
        Color color = empty || loaded == 0 ? RetroUI.Red : loaded <= magazine / 4 ? RetroUI.Yellow : RetroUI.Bone;
        if (reload > 0f && Mathf.Repeat(Time.time, 0.3f) < 0.2f) RetroUI.Words("RELOADING", new Rect(box.x + 8, box.y + 9, 100, 8), RetroUI.Amber, TextAnchor.UpperLeft, 1, true);
        else if (reload <= 0f && empty) RetroUI.Words("EMPTY!", new Rect(box.x + 8, box.y + 6, 100, 16), color, TextAnchor.UpperLeft, 2, true);
        else if (reload <= 0f) RetroUI.Words(loaded.ToString("00"), new Rect(box.x + 8, box.y + 6, 60, 16), color, TextAnchor.UpperLeft, 2, true);
        RetroUI.Words("/" + spare, new Rect(box.x, box.y + 7, box.width - 8, 16), RetroUI.Dim, TextAnchor.UpperRight);

        int shown = reload > 0f ? Mathf.FloorToInt(Mathf.Clamp01((reload - 0.6f) / 0.35f) * magazine) : loaded;
        for (int i = 0; i < magazine; i++) RetroUI.Icon(i < shown ? "Bullet" : "BulletSpent", box.x + 8 + i * 9, box.y + 30);
        if (empty) RetroUI.KeyWords("[LMB] hit with it", box.x - 4, box.y - 22, RetroUI.Bone);
    }

    // Four small ticks. They open up as you move, and a cross flashes when you hit something.
    public static void Crosshair(float spread, float aiming, float hit, bool head)
    {
        float x = Mathf.Floor(RetroUI.W / 2f), y = Mathf.Floor(RetroUI.H / 2f);
        if (aiming < 0.6f)
        {
            float gap = Mathf.Round(4f + spread * 7f);
            Color color = new Color(0.95f, 0.92f, 0.82f, 0.85f * (1f - aiming));
            Color edge = new Color(0f, 0f, 0f, 0.4f * (1f - aiming));
            for (int side = -1; side <= 1; side += 2)
            {
                Rect flat = new Rect(side < 0 ? x - gap - 4 : x + gap + 1, y, 4, 1);
                Rect tall = new Rect(x, side < 0 ? y - gap - 4 : y + gap + 1, 1, 4);
                RetroUI.Fill(new Rect(flat.x - 1, flat.y - 1, 6, 3), edge);
                RetroUI.Fill(new Rect(tall.x - 1, tall.y - 1, 3, 6), edge);
                RetroUI.Fill(flat, color);
                RetroUI.Fill(tall, color);
            }
        }
        if (hit <= 0f) return;
        Color mark = head ? RetroUI.Red : Color.white;
        for (int i = 3; i < (head ? 10 : 8); i++)
        {
            RetroUI.Fill(new Rect(x + i, y + i, 1, 1), mark);
            RetroUI.Fill(new Rect(x - i, y + i, 1, 1), mark);
            RetroUI.Fill(new Rect(x + i, y - i, 1, 1), mark);
            RetroUI.Fill(new Rect(x - i, y - i, 1, 1), mark);
        }
    }

    // Top left: what dispatch wants.
    public static void Dispatch(string order, int cans, int cansNeeded, string code)
    {
        Rect box = new Rect(12, 12, 236, cansNeeded > 0 ? 50 : 34);
        RetroUI.Panel(box, "DISPATCH");
        if (Mathf.Repeat(Time.time, 1.2f) < 0.6f) RetroUI.Fill(new Rect(box.xMax - 10, box.y + 5, 5, 5), RetroUI.Red);
        RetroUI.Words(order, new Rect(box.x + 7, box.y + 16, box.width - 14, 16), RetroUI.Bone);
        for (int i = 0; i < cansNeeded; i++) RetroUI.Icon(i < cans ? "Can" : "CanEmpty", box.x + 8 + i * 15, box.y + 34);
        if (!string.IsNullOrEmpty(code)) RetroUI.Words("CODE " + code, new Rect(box.x, box.y + 33, box.width - 7, 16), RetroUI.Dim, TextAnchor.UpperRight);
    }

    // Top right. gained floats up for a moment after you get paid.
    public static void Cash(int amount, int gained, float since)
    {
        string text = "$" + amount;
        float width = Mathf.Max(84f, RetroUI.WidthOf(text, 2, true) + 20f);
        Rect box = new Rect(RetroUI.W - width - 12, 12, width, 30);
        RetroUI.Panel(box);
        RetroUI.Fill(new Rect(box.x + 4, box.y + 4, box.width - 8, box.height - 8), new Color(0.02f, 0.05f, 0.03f));
        RetroUI.Words(text, new Rect(box.x, box.y + 7, box.width - 10, 16), RetroUI.Green, TextAnchor.UpperRight, 2, true, false);
        if (since > 1.6f || gained == 0) return;
        Color color = gained > 0 ? RetroUI.Green : RetroUI.Red;
        color.a = Mathf.Clamp01((1.6f - since) * 2f);
        RetroUI.Words((gained > 0 ? "+$" : "-$") + Mathf.Abs(gained), new Rect(box.x - 104, box.y + 11 - Mathf.Min(since * 6f, 6f), 98, 8), color, TextAnchor.UpperRight, 1, true);
    }

    static string WaveTitle(int number, int most) => number > most ? "OVERTIME " + (number - most) : "WAVE " + number + " OF " + most;

    // Top middle: how long you have, and what dispatch knows about them.
    public static void Countdown(int number, int most, float seconds, string warning, float sinceCleared)
    {
        int left = Mathf.CeilToInt(seconds);
        bool soon = left <= 10;
        float width = Mathf.Max(236f, RetroUI.WidthOf(warning) + 22f);
        Rect box = new Rect(Mathf.Round((RetroUI.W - width) / 2f), 12, width, 62);
        RetroUI.Panel(box, WaveTitle(number, most) + " IN");
        Color color = !soon ? RetroUI.Green : Mathf.Repeat(seconds, 1f) > 0.5f ? RetroUI.Red : new Color(0.55f, 0.12f, 0.09f);
        RetroUI.Words(left / 60 + ":" + (left % 60).ToString("00"), new Rect(box.x, box.y + 20, box.width + 2, 16), color, TextAnchor.UpperCenter, 2, true);
        RetroUI.Words(warning, new Rect(box.x, box.y + 41, box.width, 16), RetroUI.Bone, TextAnchor.UpperCenter);

        if (soon && left > 0 && left <= 5)
        {
            float into = 1f - Mathf.Repeat(seconds, 1f);
            RetroUI.Words(left.ToString(), new Rect(0, RetroUI.H * 0.26f, RetroUI.W + 4, 40), new Color(0.9f, 0.2f, 0.15f, Mathf.Clamp01(1.3f - into)), TextAnchor.UpperCenter, 5, true);
        }
        if (sinceCleared < 3f) Banner(number - 1 > most ? "STILL ALIVE" : "WAVE " + (number - 1) + " CLEARED", "Haul the bodies. Spend the cash. Fix the boards.", RetroUI.Green, sinceCleared, 3f);
    }

    // Top middle during a wave, plus a big announcement when it begins.
    public static void Wave(int number, int most, int left, string name, float since)
    {
        float middle = RetroUI.W / 2f;
        RetroUI.Words(WaveTitle(number, most), new Rect(middle - 100, 14, 200, 8), RetroUI.Red, TextAnchor.UpperCenter, 1, true);
        RetroUI.Icon("Skull", middle - 16, 27);
        RetroUI.Words(left.ToString(), new Rect(middle + 1, 25, 60, 16), RetroUI.Bone);
        if (since < 3f) Banner(name, number > most ? "" : WaveTitle(number, most), new Color(0.9f, 0.2f, 0.15f), since, 3f);
    }

    static void Banner(string big, string small, Color color, float since, float lasts)
    {
        float fade = Mathf.Clamp01(Mathf.Min(since * 5f, (lasts - since) * 1.6f));
        float y = Mathf.Round(RetroUI.H * 0.24f), tall = small.Length > 0 ? 58 : 38;
        RetroUI.Fill(new Rect(0, y - 8, RetroUI.W + 1, tall), new Color(0f, 0f, 0f, 0.6f * fade));
        RetroUI.Tile("Hazard", new Rect(0, y - 14, RetroUI.W + 1, 6), new Color(1f, 1f, 1f, fade));
        RetroUI.Tile("Hazard", new Rect(0, y + tall - 8, RetroUI.W + 1, 6), new Color(1f, 1f, 1f, fade));
        float jump = since < 0.25f ? Mathf.Round(Random.Range(-2f, 2f)) : 0f;
        color.a = fade;
        RetroUI.Words(big, new Rect(jump, y + 1, RetroUI.W + 3, 24), color, TextAnchor.UpperCenter, RetroUI.WidthOf(big, 3, true) < RetroUI.W - 40 ? 3 : 2, true);
        RetroUI.Words(small, new Rect(0, y + 29, RetroUI.W, 16), new Color(RetroUI.Bone.r, RetroUI.Bone.g, RetroUI.Bone.b, fade), TextAnchor.UpperCenter);
    }

    // Types the room's name when you walk in, then fades.
    public static void Room(string name, float since)
    {
        if (since > 3f || name.Length == 0) return;
        int letters = Mathf.Min(name.Length, Mathf.FloorToInt(since * 22f));
        Color color = RetroUI.Bone;
        color.a = Mathf.Clamp01((3f - since) * 1.5f);
        float width = RetroUI.WidthOf(name.ToUpper(), 1, true);
        bool cursor = Mathf.Repeat(since, 0.4f) < 0.2f;
        RetroUI.Words(name.ToUpper().Substring(0, letters) + (cursor ? "_" : ""), new Rect(Mathf.Round((RetroUI.W - width) / 2f), RetroUI.H - 32, width + 20, 8), color, TextAnchor.UpperLeft, 1, true);
    }

    // What the reaper sells. Rows are "1|12 bullets|40".
    public static void Vending(string[] rows, int cash, string message)
    {
        float height = 44 + rows.Length * 19 + (string.IsNullOrEmpty(message) ? 0 : 18);
        Rect box = new Rect(Mathf.Round(RetroUI.W / 2f - 130), Mathf.Round(RetroUI.H * 0.56f), 260, height);
        RetroUI.Panel(box);
        RetroUI.Fill(new Rect(box.x + 4, box.y + 4, box.width - 8, 20), new Color(0.5f, 0.07f, 0.06f));
        RetroUI.Words("DEAD STOCK", new Rect(box.x, box.y + 10, box.width, 8), Mathf.Repeat(Time.time, 3f) < 0.08f ? RetroUI.Dim : RetroUI.Yellow, TextAnchor.UpperCenter, 1, true);
        RetroUI.Fill(new Rect(box.x + 4, box.y + 28, box.width - 8, box.height - 32), new Color(0.02f, 0.05f, 0.03f));
        float y = box.y + 33;
        foreach (string row in rows)
        {
            string[] part = row.Split('|');
            bool can = cash >= int.Parse(part[2]);
            Color color = can ? RetroUI.Green : new Color(0.3f, 0.42f, 0.28f);
            RetroUI.KeyWords("[" + part[0] + "]", box.x + 12, y, color);
            RetroUI.Words(part[1], new Rect(box.x + 34, y, 160, 16), color);
            RetroUI.Words("$" + part[2], new Rect(box.x, y, box.width - 14, 16), can ? color : RetroUI.Red, TextAnchor.UpperRight);
            y += 19;
        }
        RetroUI.Words(message, new Rect(box.x, y + 1, box.width, 16), RetroUI.Amber, TextAnchor.UpperCenter);
    }

    // Big words in the middle, for when things go wrong.
    public static void Alarm(string title, string text, float progress)
    {
        float y = Mathf.Round(RetroUI.H * 0.3f);
        bool blink = Mathf.Repeat(Time.time, 0.8f) < 0.55f;
        RetroUI.Words(title, new Rect(0, y, RetroUI.W, 16), blink ? RetroUI.Red : new Color(0.5f, 0.1f, 0.08f), TextAnchor.UpperCenter, 2, true);
        y += 24;
        foreach (string line in text.Split('\n'))
        {
            float width = RetroUI.KeyWords(line, 0, 0, RetroUI.Bone, true);
            RetroUI.KeyWords(line, Mathf.Round((RetroUI.W - width) / 2f), y, RetroUI.Bone);
            y += 19;
        }
        if (progress > 0f) RetroUI.Blocks(new Rect(RetroUI.W / 2f - 90, y + 4, 180, 10), progress, 24, RetroUI.Green);
    }

    // Test numbers, out of the way under the cash. F3 hides them.
    public static void Testing(string[] lines)
    {
        Rect box = new Rect(RetroUI.W - 178, 52, 166, 8 + lines.Length * 14);
        RetroUI.Fill(box, new Color(0f, 0f, 0f, 0.45f));
        for (int i = 0; i < lines.Length; i++) RetroUI.Words(lines[i], new Rect(box.x + 6, box.y + 2 + i * 14, 160, 16), RetroUI.Dim);
    }
}

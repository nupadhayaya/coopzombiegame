using UnityEngine;

// The full-screen pages: main menu, connecting, pause and the report at the end.
// JoinMenu and GasRun decide when to show them and what the buttons do.
public static class RetroMenu
{
    public enum Pick { Nothing, HostOnline, JoinOnline, HostHere, JoinHere, Quit, Resume, Leave, Cancel }

    public static Pick Main(ref string code, ref string yourName, ref int character, string[] names, string[] about, string status, bool busy, bool showQuit)
    {
        Pick pick = Pick.Nothing;
        float width = RetroUI.W, height = RetroUI.H;
        RetroUI.Television(0.62f);

        // The stripe down the left side
        RetroUI.Tile("Hazard", new Rect(0, 0, 14, height + 1), Color.white);
        RetroUI.Fill(new Rect(14, 0, 2, height + 1), Color.black);

        float logo = Mathf.Max(1f, Mathf.Floor(Mathf.Min(height * 0.3f / 72f, width * 0.5f / 232f)));
        RetroUI.Icon("Logo", 40, Mathf.Round(height * 0.06f), logo);
        float y = Mathf.Round(height * 0.06f + 72f * logo + 20f);

        GUI.enabled = !busy;
        const float Left = 40, Wide = 250, Row = 22;
        RetroUI.Words("YOUR NAME", new Rect(Left, y + 3, 100, 16), RetroUI.Dim);
        yourName = RetroUI.TypeIn(new Rect(Left + 92, y, Wide - 92, Row), yourName, CrewRoom.LongestName);
        y += Row + 10;
        RetroUI.Words("ONLINE", new Rect(Left, y, Wide, 16), RetroUI.Dim);
        y += 18;
        if (RetroUI.Choice(new Rect(Left, y, Wide, Row), "HOST A GAME")) pick = Pick.HostOnline;
        y += Row + 2;
        if (RetroUI.Choice(new Rect(Left, y, 142, Row), "JOIN CODE")) pick = Pick.JoinOnline;
        code = RetroUI.TypeIn(new Rect(Left + 148, y, Wide - 148, Row), code, 10).ToUpper();
        y += Row + 12;

        RetroUI.Words("THIS COMPUTER", new Rect(Left, y, Wide, 16), RetroUI.Dim);
        y += 18;
        if (RetroUI.Choice(new Rect(Left, y, Wide, Row), "HOST")) pick = Pick.HostHere;
        y += Row + 2;
        if (RetroUI.Choice(new Rect(Left, y, Wide, Row), "JOIN")) pick = Pick.JoinHere;
        y += Row + 12;
        GUI.enabled = true;
        if (showQuit && RetroUI.Choice(new Rect(Left, y, Wide, Row), "CLOCK OUT")) pick = Pick.Quit;

        if (!string.IsNullOrEmpty(status)) RetroUI.Words(status, new Rect(Left, height - 44, width - 380, 34), RetroUI.Red, TextAnchor.LowerLeft, 1, false, true, true);
        EmployeeCard(new Rect(width - 312, Mathf.Round((height - 368) / 2f), 272, 368), ref character, names, about);
        RetroUI.Lines();
        return pick;
    }

    static void EmployeeCard(Rect r, ref int character, string[] names, string[] about)
    {
        // A laminated badge on a clip
        RetroUI.Fill(new Rect(r.x + 5, r.y + 6, r.width, r.height), new Color(0f, 0f, 0f, 0.5f));
        RetroUI.Fill(r, new Color(0.86f, 0.81f, 0.68f));
        RetroUI.Fill(new Rect(r.x, r.y, r.width, 40), new Color(0.6f, 0.11f, 0.09f));
        RetroUI.Fill(new Rect(r.center.x - 22, r.y + 5, 44, 7), new Color(0.1f, 0.08f, 0.07f));
        RetroUI.Words("LAST RESPONDERS", new Rect(r.x, r.y + 20, r.width, 8), RetroUI.Bone, TextAnchor.UpperCenter, 1, true);

        Rect photo = new Rect(r.center.x - 66, r.y + 52, 132, 132);
        RetroUI.Fill(new Rect(photo.x - 3, photo.y - 3, photo.width + 6, photo.height + 6), RetroUI.Ink);
        RetroUI.Fill(photo, new Color(0.32f, 0.36f, 0.38f));
        for (int i = 1; i < 7; i++) RetroUI.Fill(new Rect(photo.x, photo.y + i * 19, photo.width, 1), new Color(0f, 0f, 0f, 0.18f));    // height chart
        RetroUI.Face(character, photo, Color.white);

        if (Arrow(new Rect(r.x + 14, photo.center.y - 20, 36, 40), "<")) character--;
        if (Arrow(new Rect(r.xMax - 50, photo.center.y - 20, 36, 40), ">")) character++;
        character = (character + names.Length) % names.Length;

        float y = photo.yMax + 12;
        string name = names[character].ToUpper();
        bool small = RetroUI.WidthOf(name, 1, true) > r.width - 24;
        RetroUI.Words(name, new Rect(r.x + 8, y, r.width - 16, 16), RetroUI.Ink, TextAnchor.UpperCenter, 1, !small, false);
        y += 18;
        RetroUI.Fill(new Rect(r.x + 16, y, r.width - 32, 1), new Color(0.5f, 0.42f, 0.34f));
        y += 6;
        RetroUI.Words(about[character], new Rect(r.x + 18, y, r.width - 36, 90), new Color(0.27f, 0.2f, 0.17f), TextAnchor.UpperLeft, 1, false, false, true);

        // Every badge has a number, and a barcode nobody scans
        System.Random dice = new System.Random(character * 77 + 5);
        float x = r.x + 18;
        while (x < r.x + 108)
        {
            float thick = dice.Next(1, 4);
            RetroUI.Fill(new Rect(x, r.yMax - 32, thick, 18), RetroUI.Ink);
            x += thick + dice.Next(1, 4);
        }
        RetroUI.Words("No. 000" + (character + 1), new Rect(r.x, r.yMax - 32, r.width - 18, 16), RetroUI.Ink, TextAnchor.UpperRight, 1, false, false);
    }

    static bool Arrow(Rect r, string text)
    {
        bool hover = RetroUI.Hover(r);
        RetroUI.Fill(r, hover ? RetroUI.Amber : RetroUI.Ink);
        RetroUI.Words(text, new Rect(r.x + 1, r.center.y - 8, r.width, 16), hover ? RetroUI.Ink : RetroUI.Bone, TextAnchor.UpperCenter, 2, true, false);
        return RetroUI.Click(r);
    }

    public static Pick Connecting(string text, bool canCancel)
    {
        RetroUI.Television(0.8f);
        string dots = new string('.', (int)Mathf.Repeat(Time.unscaledTime * 3f, 4f));
        float width = RetroUI.WidthOf(text + "...", 1, true);
        float y = Mathf.Round(RetroUI.H / 2f - 20);
        RetroUI.Words(text + dots, new Rect(Mathf.Round((RetroUI.W - width) / 2f), y, width + 20, 8), RetroUI.Amber, TextAnchor.UpperLeft, 1, true);
        bool cancel = canCancel && RetroUI.Choice(new Rect(Mathf.Round(RetroUI.W / 2f - 60), y + 24, 120, 22), "HANG UP");
        RetroUI.Lines();
        return cancel ? Pick.Cancel : Pick.Nothing;
    }

    static readonly string[] Controls =
    {
        "[WASD] move", "[Shift] sprint", "[C] slide", "[Space] jump, vault",
        "[LMB] shoot", "[RMB] aim, throw", "[R] reload", "[E] carry, take",
        "[F] nail, pour, help up", "[T] take a plank down", "[1]-[5] buy", "[F3] test numbers"
    };

    public static Pick Pause(string code, bool host)
    {
        Pick pick = Pick.Nothing;
        RetroUI.Television(0.68f);

        // Like stopping a video tape
        if (Mathf.Repeat(Time.unscaledTime, 1.2f) < 0.8f)
        {
            RetroUI.Fill(new Rect(41, 34, 7, 24), Color.white);
            RetroUI.Fill(new Rect(54, 34, 7, 24), Color.white);
        }
        RetroUI.Words("PAUSE", new Rect(72, 35, 300, 24), Color.white, TextAnchor.UpperLeft, 3, true);
        int seconds = (int)Time.timeSinceLevelLoad;
        RetroUI.Words("SP  " + seconds / 3600 + ":" + (seconds / 60 % 60).ToString("00") + ":" + (seconds % 60).ToString("00"), new Rect(0, 38, RetroUI.W - 40, 16), Color.white, TextAnchor.UpperRight, 2, true);

        float y = Mathf.Round(RetroUI.H * 0.27f);
        if (RetroUI.Choice(new Rect(36, y, 270, 24), "KEEP WORKING")) pick = Pick.Resume;
        if (RetroUI.Choice(new Rect(36, y + 28, 270, 24), host ? "END IT FOR EVERYONE" : "WALK OFF THE JOB")) pick = Pick.Leave;
        if (!string.IsNullOrEmpty(code))
        {
            RetroUI.Words("FRIENDS JOIN WITH", new Rect(56, y + 70, 200, 16), RetroUI.Dim);
            RetroUI.Words(code, new Rect(56, y + 88, 300, 16), RetroUI.Amber, TextAnchor.UpperLeft, 2, true);
        }

        Rect box = new Rect(RetroUI.W - 260, y - 4, 220, 24 + Controls.Length * 20);
        RetroUI.Panel(box, "CONTROLS");
        for (int i = 0; i < Controls.Length; i++) RetroUI.KeyWords(Controls[i], box.x + 10, box.y + 20 + i * 20, RetroUI.Bone);
        RetroUI.Words("The zombies don't stop while you read this.", new Rect(40, RetroUI.H - 38, 500, 16), RetroUI.Dim);
        RetroUI.Lines();
        return pick;
    }

    // The van ride: black bars like a film, and what people say at the bottom.
    public static void Ride(string speaker, string words, string all, bool stranger, float dark, bool title, int skip, int people)
    {
        float bar = Mathf.Round(RetroUI.H * 0.085f);
        RetroUI.Picture("Vignette", new Rect(0, 0, RetroUI.W + 1, RetroUI.H + 1), new Color(1f, 1f, 1f, 0.7f));
        RetroUI.Fill(new Rect(0, 0, RetroUI.W + 1, RetroUI.H + 1), new Color(0f, 0f, 0f, dark));
        RetroUI.Fill(new Rect(0, 0, RetroUI.W + 1, bar), Color.black);
        RetroUI.Fill(new Rect(0, RetroUI.H - bar, RetroUI.W + 1, bar + 1), Color.black);

        if (words.Length > 0)
        {
            // Sized for the whole line, so it doesn't move while it types.
            float width = RetroUI.WidthOf(all, 2);
            int size = width < RetroUI.W - 60 ? 2 : 1;
            width = RetroUI.WidthOf(all, size);
            float x = Mathf.Round((RetroUI.W - width) / 2f), y = RetroUI.H - bar - 26 - 16 * size;
            Color color = stranger ? RetroUI.Red : RetroUI.Amber;
            float name = RetroUI.WidthOf(speaker, 1, true);
            RetroUI.Fill(new Rect(x - 10, y - 20, name + 20, 16), new Color(0f, 0f, 0f, 0.8f));
            RetroUI.Words(speaker, new Rect(x, y - 16, 300, 8), color, TextAnchor.UpperLeft, 1, true);
            RetroUI.Fill(new Rect(x - 10, y - 4, width + 20, 16 * size + 8), new Color(0f, 0f, 0f, 0.62f));
            RetroUI.Words(words, new Rect(x, y - 1, width + 40, 16 * size), RetroUI.Bone, TextAnchor.UpperLeft, size);
        }

        if (title)
        {
            float logo = Mathf.Max(1f, Mathf.Floor(RetroUI.W * 0.5f / 232f));
            RetroUI.Icon("Logo", Mathf.Round((RetroUI.W - 232f * logo) / 2f), Mathf.Round(RetroUI.H / 2f - 40f * logo), logo);
        }
        else
        {
            string hint = "[Space] skip" + (people > 1 && skip > 0 ? "  " + skip + "/" + people : "");
            RetroUI.KeyWords(hint, RetroUI.W - RetroUI.KeyWords(hint, 0, 0, RetroUI.Dim, true) - 16, RetroUI.H - bar / 2f - 9, RetroUI.Dim);
        }
        RetroUI.Lines();
    }

    // The paperwork. Rows are "Time|4:32".
    public static void Report(bool lost, string subtitle, string[] rows, string footer)
    {
        RetroUI.Television(0.6f);
        Rect page = new Rect(Mathf.Round(RetroUI.W / 2f - 138), Mathf.Round(RetroUI.H / 2f - 180), 276, 360);
        RetroUI.Picture("Paper", new Rect(page.x + 5, page.y + 6, page.width, page.height), new Color(0f, 0f, 0f, 0.55f));
        RetroUI.Picture("Paper", page, Color.white);
        RetroUI.Words("INCIDENT REPORT", new Rect(page.x, page.y + 26, page.width, 8), RetroUI.Ink, TextAnchor.UpperCenter, 1, true, false);
        RetroUI.Words(subtitle, new Rect(page.x + 44, page.y + 44, page.width - 64, 50), RetroUI.Ink, TextAnchor.UpperLeft, 1, false, false, true);
        float y = page.y + 98;
        foreach (string row in rows)
        {
            string[] part = row.Split('|');
            RetroUI.Words(part[0], new Rect(page.x + 44, y, 150, 16), new Color(0.4f, 0.32f, 0.27f), TextAnchor.UpperLeft, 1, false, false);
            RetroUI.Words(part[1], new Rect(page.x, y, page.width - 26, 16), RetroUI.Ink, TextAnchor.UpperRight, 1, false, false);
            y += 20;
        }

        // Somebody at the office stamps it, not very straight
        Matrix4x4 before = GUI.matrix;
        Rect stamp = new Rect(page.x + 34, page.y + 258, 208, 38);
        Color ink = lost ? new Color(0.72f, 0.08f, 0.06f, 0.85f) : new Color(0.1f, 0.4f, 0.16f, 0.85f);
        GUIUtility.RotateAroundPivot(-9f, stamp.center * RetroUI.Scale);
        RetroUI.Fill(new Rect(stamp.x, stamp.y, stamp.width, 3), ink);
        RetroUI.Fill(new Rect(stamp.x, stamp.yMax - 3, stamp.width, 3), ink);
        RetroUI.Fill(new Rect(stamp.x, stamp.y, 3, stamp.height), ink);
        RetroUI.Fill(new Rect(stamp.xMax - 3, stamp.y, 3, stamp.height), ink);
        RetroUI.Words(lost ? "TOTAL LOSS" : "SURVIVED", new Rect(stamp.x, stamp.y + 12, stamp.width + 2, 16), ink, TextAnchor.UpperCenter, 2, true, false);
        GUI.matrix = before;

        float width = RetroUI.KeyWords(footer, 0, 0, RetroUI.Bone, true);
        if (Mathf.Repeat(Time.unscaledTime, 1f) < 0.7f) RetroUI.KeyWords(footer, Mathf.Round((RetroUI.W - width) / 2f), page.yMax + 8, RetroUI.Bone);
        RetroUI.Lines();
    }
}

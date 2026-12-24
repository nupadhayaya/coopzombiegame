using UnityEngine;

// How the crew room looks: a card under each of the four people, and the job sheet on
// the right. CrewRoom fills it in and does what the buttons say. LobbyStage puts the
// real characters above the cards, so both use the same measurements.
public static class RetroLobby
{
    public enum Pick { Nothing, Character, Rule, Ready, Start, WalkIn, SendHome, Leave, Copy }

    public struct Card
    {
        public bool taken, you, host, ready;
        public string name;
        public int character;
    }

    public class Room
    {
        public Card[] cards;
        public string code;         // empty when it isn't online
        public int rules;
        public bool host;           // is this the host's screen?
        public bool running;        // the others are already working
        public int waitingFor;      // how many aren't ready
        public bool justCopied;
    }

    const float Sheet = 244, Edge = 12, CardHeight = 106;

    static float Left => RetroUI.W - Sheet - Edge * 3f;         // room for the four slots
    public static float SlotWidth => Mathf.Min(200f, Mathf.Floor(Left / 4f));
    public static float SlotCenter(int slot) => Mathf.Round(Edge + Left / 2f + (slot - 1.5f) * SlotWidth);
    public static float CardTop => RetroUI.H - CardHeight - Edge;

    public static Pick Draw(Room room, out int which, out int step)
    {
        Pick pick = Pick.Nothing;
        which = 0;
        step = 0;

        // Darker at the top and bottom, so the people in the middle stay easy to see.
        Rect all = new Rect(0, 0, RetroUI.W + 1, RetroUI.H + 1);
        RetroUI.Tile("Static", all, new Color(1f, 1f, 1f, 0.03f), Mathf.Floor(Time.unscaledTime * 14f) * 0.37f);
        RetroUI.Picture("Vignette", all, new Color(1f, 1f, 1f, 0.35f));
        RetroUI.Fill(new Rect(0, 0, RetroUI.W + 1, 62), new Color(0.03f, 0.022f, 0.02f, 0.72f));
        RetroUI.Tile("Hazard", new Rect(0, 62, RetroUI.W + 1, 5), new Color(1f, 1f, 1f, 0.9f));

        int here = 0, me = -1;
        for (int i = 0; i < room.cards.Length; i++)
        {
            if (!room.cards[i].taken) continue;
            here++;
            if (room.cards[i].you) me = i;
        }
        RetroUI.Words("CREW ROOM", new Rect(Edge + 6, 14, 400, 16), RetroUI.Amber, TextAnchor.UpperLeft, 2, true);
        RetroUI.Words(room.running ? "The others are already out there." : here < room.cards.Length ? here + " of 4 here. Pick who you are, then press ready." : "Full crew. Pick who you are, then press ready.",
            new Rect(Edge + 6, 38, 500, 16), RetroUI.Bone);

        for (int i = 0; i < room.cards.Length; i++)
        {
            Pick inCard = Slot(room, i, ref step);
            if (inCard == Pick.Nothing) continue;
            pick = inCard;
            which = i;
        }

        Pick onSheet = JobSheet(room, me, ref which, ref step);
        if (onSheet != Pick.Nothing) pick = onSheet;
        RetroUI.Lines();
        return pick;
    }

    static Pick Slot(Room room, int slot, ref int step)
    {
        Pick pick = Pick.Nothing;
        Card card = room.cards[slot];
        float middle = SlotCenter(slot);
        Rect r = new Rect(middle - SlotWidth / 2f + 4, CardTop, SlotWidth - 8, CardHeight);

        if (!card.taken)
        {
            // A chalk outline where somebody could stand
            Color chalk = new Color(0.9f, 0.85f, 0.73f, 0.28f);
            Rect gap = new Rect(middle - 34, CardTop - 190, 68, 172);
            for (float y = gap.y; y < gap.yMax; y += 12)
            {
                RetroUI.Fill(new Rect(gap.x, y, 2, 6), chalk);
                RetroUI.Fill(new Rect(gap.xMax - 2, y, 2, 6), chalk);
            }
            for (float x = gap.x; x < gap.xMax; x += 12)
            {
                RetroUI.Fill(new Rect(x, gap.y, 6, 2), chalk);
                RetroUI.Fill(new Rect(x, gap.yMax, 6, 2), chalk);
            }
            RetroUI.Words("?", new Rect(gap.x, gap.center.y - 12, gap.width + 2, 24), chalk, TextAnchor.UpperCenter, 3, true, false);

            RetroUI.Fill(r, new Color(0.055f, 0.048f, 0.045f, 0.6f));
            RetroUI.Fill(new Rect(r.x, r.y, r.width, 2), RetroUI.Dim);
            RetroUI.Words("OPEN", new Rect(r.x, r.y + 30, r.width, 8), RetroUI.Dim, TextAnchor.UpperCenter, 1, true);
            RetroUI.Words(string.IsNullOrEmpty(room.code) ? "waiting for someone" : "send them the code", new Rect(r.x, r.y + 48, r.width, 16), RetroUI.Dim, TextAnchor.UpperCenter);
            return pick;
        }

        RetroUI.Panel(r);
        Color stripe = card.ready || card.host ? RetroUI.Green : RetroUI.Amber;
        RetroUI.Fill(new Rect(r.x + 1, r.y + 1, r.width - 2, 20), card.you ? stripe : new Color(stripe.r * 0.45f, stripe.g * 0.45f, stripe.b * 0.45f));
        Color ink = card.you ? RetroUI.Ink : RetroUI.Bone;
        RetroUI.Words(card.name, new Rect(r.x + 8, r.y + 3, r.width - 40, 16), ink, TextAnchor.UpperLeft, 1, false, !card.you);
        if (card.host) RetroUI.Words("HOST", new Rect(r.x, r.y + 3, r.width - 8, 16), ink, TextAnchor.UpperRight, 1, false, !card.you);
        else if (room.host)
        {
            Rect cross = new Rect(r.xMax - 21, r.y + 1, 20, 20);
            bool over = RetroUI.Hover(cross);
            RetroUI.Fill(cross, over ? RetroUI.Red : new Color(0f, 0f, 0f, 0.35f));
            RetroUI.Words("X", new Rect(cross.x + 1, cross.y + 6, cross.width, 8), RetroUI.Bone, TextAnchor.UpperCenter, 1, true, false);
            if (RetroUI.Click(cross)) pick = Pick.SendHome;
        }

        // Doug's name is long, so he goes by the short one here.
        string character = CrewAnimator.ShortName(card.character).ToUpper();
        RetroUI.Words(character, new Rect(r.x, r.y + 38, r.width + 1, 8), RetroUI.Bone, TextAnchor.UpperCenter, 1, true);
        if (card.you)
        {
            if (Arrow(new Rect(r.x + 5, r.y + 30, 24, 24), "<"))
            {
                pick = Pick.Character;
                step = -1;
            }
            if (Arrow(new Rect(r.xMax - 29, r.y + 30, 24, 24), ">"))
            {
                pick = Pick.Character;
                step = 1;
            }
        }

        RetroUI.Fill(new Rect(r.x + 8, r.y + 64, r.width - 16, 1), new Color(0.2f, 0.17f, 0.15f));
        bool blink = Mathf.Repeat(Time.unscaledTime, 1f) < 0.65f;
        if (room.running && !card.you) RetroUI.Words("ON THE JOB", new Rect(r.x, r.y + 80, r.width + 1, 8), RetroUI.Dim, TextAnchor.UpperCenter, 1, true);
        else if (card.host) RetroUI.Words(room.waitingFor > 0 ? "WAITING" : "SET TO GO", new Rect(r.x, r.y + 80, r.width + 1, 8), room.waitingFor > 0 ? RetroUI.Dim : RetroUI.Green, TextAnchor.UpperCenter, 1, true);
        else if (card.ready) RetroUI.Words("READY", new Rect(r.x, r.y + 80, r.width + 1, 8), RetroUI.Green, TextAnchor.UpperCenter, 1, true);
        else RetroUI.Words("choosing" + (blink ? "..." : "   "), new Rect(r.x, r.y + 76, r.width, 16), RetroUI.Amber, TextAnchor.UpperCenter);
        return pick;
    }

    static Pick JobSheet(Room room, int me, ref int which, ref int step)
    {
        Pick pick = Pick.Nothing;
        float x = RetroUI.W - Sheet - Edge, y = Edge;

        // The code friends type in
        Rect box = new Rect(x, y, Sheet, 62);
        RetroUI.Panel(box, string.IsNullOrEmpty(room.code) ? "THIS COMPUTER" : "JOIN CODE");
        if (string.IsNullOrEmpty(room.code)) RetroUI.Words("The other window presses JOIN under THIS COMPUTER.", new Rect(x + 10, y + 20, Sheet - 20, 36), RetroUI.Bone, TextAnchor.UpperLeft, 1, false, true, true);
        else
        {
            RetroUI.Words(room.code, new Rect(x + 10, y + 28, 150, 16), RetroUI.Amber, TextAnchor.UpperLeft, 2, true);
            if (Button(new Rect(x + Sheet - 76, y + 24, 66, 24), room.justCopied ? "DONE" : "COPY", RetroUI.Amber)) pick = Pick.Copy;
        }
        y += box.height + 10;

        // The settings
        const float Row = 21;
        bool canChange = room.host && !room.running;
        box = new Rect(x, y, Sheet, 18 + JobRules.All.Length * Row + 40);
        RetroUI.Panel(box, "SETTINGS");
        string hint = canChange ? JobRules.All[0].hint : "The host decides this.";
        for (int i = 0; i < JobRules.All.Length; i++)
        {
            JobRules.Setting setting = JobRules.All[i];
            Rect line = new Rect(x + 2, y + 17 + i * Row, Sheet - 4, Row);
            if (RetroUI.Hover(line))
            {
                RetroUI.Fill(line, new Color(1f, 0.72f, 0.28f, 0.14f));
                hint = setting.hint;
            }
            int choice = JobRules.Choice(room.rules, i);
            RetroUI.Words(setting.name, new Rect(line.x + 8, line.y + 3, 130, 16), RetroUI.Bone);
            const float Side = 88;
            Rect value = new Rect(line.xMax - Side - 4, line.y + 1, Side, Row - 2);
            RetroUI.Words(setting.options[choice], new Rect(value.x, value.y + 2, value.width, 16), choice == setting.normal ? RetroUI.Bone : RetroUI.Yellow, TextAnchor.UpperCenter);
            if (!canChange) continue;
            if (SmallArrow(new Rect(value.x, value.y, 16, value.height), "<"))
            {
                pick = Pick.Rule;
                which = i;
                step = -1;
            }
            if (SmallArrow(new Rect(value.xMax - 16, value.y, 16, value.height), ">"))
            {
                pick = Pick.Rule;
                which = i;
                step = 1;
            }
        }
        RetroUI.Fill(new Rect(x + 8, box.yMax - 39, Sheet - 16, 1), new Color(0.2f, 0.17f, 0.15f));
        RetroUI.Words(hint, new Rect(x + 10, box.yMax - 36, Sheet - 18, 34), RetroUI.Dim, TextAnchor.UpperLeft, 1, false, true, true);
        y = box.yMax + 10;

        // Who you are
        if (me >= 0)
        {
            int character = room.cards[me].character;
            box = new Rect(x, y, Sheet, 102);
            RetroUI.Panel(box, "YOUR FILE");
            Rect photo = new Rect(x + 8, y + 22, 66, 66);
            RetroUI.Fill(new Rect(photo.x - 1, photo.y - 1, 68, 68), Color.black);
            RetroUI.Fill(photo, new Color(0.32f, 0.36f, 0.38f));
            RetroUI.Face(character, photo, Color.white);
            RetroUI.Words(CrewAnimator.About[character], new Rect(x + 82, y + 17, Sheet - 88, 84), RetroUI.Bone, TextAnchor.UpperLeft, 1, false, true, true);
        }

        // The big button, always at the bottom
        float bottom = RetroUI.H - Edge;
        if (Button(new Rect(x, bottom - 24, Sheet, 24), room.host ? "SEND EVERYONE HOME" : "LEAVE", RetroUI.Dim)) pick = Pick.Leave;
        Rect big = new Rect(x, bottom - 62, Sheet, 32);
        if (room.running)
        {
            if (Button(big, "WALK IN", RetroUI.Green)) pick = Pick.WalkIn;
        }
        else if (room.host)
        {
            bool was = GUI.enabled;
            GUI.enabled = was && room.waitingFor == 0;
            if (Button(big, room.waitingFor > 0 ? "WAITING FOR " + room.waitingFor : "START THE JOB", RetroUI.Green)) pick = Pick.Start;
            GUI.enabled = was;
        }
        else
        {
            bool ready = me >= 0 && room.cards[me].ready;
            if (Button(big, ready ? "NOT READY" : "READY", ready ? RetroUI.Amber : RetroUI.Green)) pick = Pick.Ready;
        }
        return pick;
    }

    static bool Button(Rect r, string text, Color color)
    {
        bool hover = RetroUI.Hover(r);
        if (!GUI.enabled) color = new Color(0.25f, 0.22f, 0.19f);
        RetroUI.Fill(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), new Color(0f, 0f, 0f, 0.6f));
        RetroUI.Fill(r, hover ? RetroUI.Bone : color);
        RetroUI.Fill(new Rect(r.x, r.yMax - 3, r.width, 3), new Color(0f, 0f, 0f, 0.3f));
        RetroUI.Words(text, new Rect(r.x, r.y + Mathf.Floor((r.height - 9) / 2f), r.width + 1, 8), GUI.enabled ? RetroUI.Ink : RetroUI.Dim, TextAnchor.UpperCenter, 1, true, false);
        return RetroUI.Click(r);
    }

    static bool Arrow(Rect r, string text)
    {
        bool hover = RetroUI.Hover(r);
        RetroUI.Fill(r, hover ? RetroUI.Amber : new Color(0.25f, 0.21f, 0.18f));
        RetroUI.Words(text, new Rect(r.x + 1, r.y + 8, r.width, 8), hover ? RetroUI.Ink : RetroUI.Bone, TextAnchor.UpperCenter, 1, true, false);
        return RetroUI.Click(r);
    }

    static bool SmallArrow(Rect r, string text)
    {
        bool hover = RetroUI.Hover(r);
        if (hover) RetroUI.Fill(r, RetroUI.Amber);
        RetroUI.Words(text, new Rect(r.x + 1, r.y + 6, r.width, 8), hover ? RetroUI.Ink : RetroUI.Amber, TextAnchor.UpperCenter, 1, true, false);
        return RetroUI.Click(r);
    }
}

using System.Collections.Generic;
using UnityEngine;

// Everything said in the van on the way to the first job, and when things happen. It
// depends on who's in the crew. To change a line, just edit it here: how long it stays
// up comes from how long it is. The numbers follow CrewAnimator.Names: 0 Chad, 1 Becky,
// 2 Handy, 3 Doug, 4 Chud, 5 Tweaker.
//
// A line can start with a move, like "[point] You should be in jail." Players only see
// the words. The moves are: [point] [sniff] [nose] [gag] [heave] [cheek] [hammer] [salute]
// and [salute all], where the others join in. VanRide has the poses.
// Words between two stars, like *heave*, are shown but not mumbled.
public static class VanTalk
{
    public const int NewGuy = 6, Driver = 7;
    const int Crew = 6;

    public class Line
    {
        public int who;
        public int to = -1;         // who it's meant for, or -1 for everyone
        public string text;
        public string move = "";
        public float at, seconds;
        public float End => at + seconds;
    }

    public class Script
    {
        public readonly List<Line> lines = new List<Line>();
        public float sees;          // people beside the road
        public float panics;        // the new guy gets up
        public float jumps;
        public float sputters;      // the van runs dry
        public float stops;
        public float points;        // the driver, once
        public float dark;          // the lamp goes out
        public float back;          // and comes on again, and he's gone
        public float black;
        public float length;

        public Line Now(float time) => lines.Find(l => time >= l.at && time < l.End);
    }

    // ---- What they say ----

    // Everyone gets one of these.
    static readonly string[] Hello =
    {
        "Full ride to ASU. Now I shoot dead people for twelve bucks an hour.",
        "I'm the nurse. I failed anatomy, but, like, emotionally I was there.",
        "My wife always said this job would kill one of us.",
        "[heave] *wheeze* I'm fine. It's the vest. I'm in peak condition.",
        "I've been asked to leave four churches and a Hooters.",
        "[nose] I'm not here for the money. I thought this was the bus."
    };

    // The new guy answers whoever spoke last.
    static readonly string[] Reply =
    {
        "You're getting twelve?",
        "So if I get bit, I just fucking die. Got it.",
        "...Which one did it kill?",
        "He's sweating through a cape. We're so fucked.",
        "How the fuck do you get kicked out of a Hooters?",
        "Somebody tell him. I'm not telling him."
    };

    // When two of them are here together: who starts, what they say, who answers.
    struct Pair
    {
        public int first, second;
        public string says, answers;
    }

    static readonly Pair[] Pairs =
    {
        Two(0, "[cheek] Be honest. If my face gets bit, can you fix it?", 1, "I couldn't fix it now."),
        Two(0, "What's the secret to a long marriage, old man?", 2, "[hammer] Couldn't tell you. Mine was pretty short."),
        Two(0, "Bro, is that a real badge?", 3, "Came with the pants. The pants rip off."),
        Two(0, "Bro, why is your ankle beeping?", 4, "Means I'm too far from my house. Or too close to yours."),
        Two(0, "What's the longest you've been awake?", 5, "What year is it?"),
        Two(1, "That's so much blood. Is any of it yours?", 2, "Not a fucking drop."),
        Two(3, "If I go down, I need mouth to mouth.", 1, "If you go down, we eat till March."),
        Two(4, "[sniff] What shampoo is that?", 1, "Pepper spray."),
        Two(1, "[point] What are you on right now?", 5, "[nose] Alphabetically?"),
        Two(3, "[point] Sir, where is your wife?", 2, "Which part?"),
        Two(2, "You got any family?", 4, "They moved. Twice. I found them both times."),
        Two(5, "Yo, who does your teeth?", 2, "Did. Past tense."),
        Two(3, "[point] I know you. You're the Foot Locker guy.", 4, "Nobody was wearing them. Most of them."),
        Two(3, "I caught you asleep in the Macy's window. In December.", 5, "I wasn't asleep. I was Joseph."),
        Two(4, "[sniff] You smell like lighter fluid.", 5, "That's cologne. It's also lunch.")
    };

    // Said when you ride alone.
    static readonly string[] Alone =
    {
        "Coach said I'd go pro or go to prison. He's dead now, so.",
        "[gag] Blood makes me throw up. So does pus. I just like the scrubs.",
        "It's so quiet at my house now. I can finally hear the fridge.",
        "They rejected my application. Joke's on them. I know where they park.",
        "I got pocket ham if you want some. It's warm.",
        "I been up nine days. You got, like, four faces. They're all nice."
    };

    // The new guy says there are people standing by the road.
    static readonly string[] Shrug =
    {
        "Vape shop must be open.",
        "Is that a line? What's it for? Should we be in it?",
        "That's her sister. Keep driving.",
        "Loitering. That's a fifty dollar fine and an ass whooping.",
        "That's how people stand when they see me coming.",
        "Oh, thank fuck. You guys see them too."
    };

    // Right after he jumps.
    static readonly string[] After =
    {
        "Dibs on his paycheck.",
        "I would've helped, but I just did my nails.",
        "Shame. He had good teeth.",
        "That vest was company property.",
        "Can we eat his body?",
        "He left half a sandwich. God is real."
    };

    // Looking back at him.
    static readonly string[] Behind =
    {
        "Didn't even tuck and roll. That's day one shit.",
        "He's fine. Necks do that.",
        "I can fix that. He won't walk, but I can fix it.",
        "[salute all] He died doing what he loved. Quitting.",
        "Aw, they're helping him up. No, they're not.",
        "That looked fun as fuck."
    };

    static readonly string[] Stopped =
    {
        "Bro, if this is a prank, I'm gonna shit myself either way.",
        "If this is a kidnapping, it's so fucking disorganized.",
        "She's dead. I know that sound.",
        "Everybody stay calm. I pissed myself, but everybody stay calm.",
        "I can't be on this street. There's a petition.",
        "We're out of gas. That's on me. I got thirsty."
    };

    static readonly string[] Gone =
    {
        "Where'd he go? Bro, he had my phone on the charger.",
        "The door never opened. I hate that. I hate that so fucking much.",
        "Seat's cold. He's been gone since Tuesday.",
        "He left without clocking out. That motherfucker.",
        "I didn't do it this time.",
        "Shit, I thought I was driving."
    };

    static Pair Two(int first, string says, int second, string answers) => new Pair { first = first, says = says, second = second, answers = answers };

    static string Bare(string text) => text.Trim('.', '!', '?', ' ');

    // ---- Putting it together. The same crew and seed give the same ride on every screen ----

    public static Script Write(int[] crew, int seed)
    {
        var dice = new System.Random(seed);
        var script = new Script();
        float time = 6.5f;          // quiet first

        void Say(int who, string text, float pause = 0.55f, int to = -1)
        {
            string move = "";
            int end = text.StartsWith("[") ? text.IndexOf(']') : -1;
            if (end > 0)
            {
                move = text.Substring(1, end - 1);
                text = text.Substring(end + 1).Trim();
            }
            float seconds = who == Driver ? 1.9f : Mathf.Clamp(1.1f + text.Length * 0.052f, 1.6f, 5f);
            if (move != "") seconds = Mathf.Max(seconds, 2.6f);     // time to see it
            script.lines.Add(new Line { who = who, to = to, text = text, move = move, at = time, seconds = seconds });
            time += seconds + pause;
        }

        // Somebody different each time, if there's anyone left to ask.
        var turns = new List<int>();
        int Next()
        {
            if (turns.Count == 0) turns.AddRange(crew);
            int pick = dice.Next(turns.Count);
            int who = turns[pick];
            turns.RemoveAt(pick);
            return who;
        }

        Say(NewGuy, "So do we get dental, or...?", 1.2f);
        Say(Driver, "...", 0.8f);
        Say(NewGuy, "Cool. Great. Love the fucking energy in here.", 1f);

        int last = crew[0];
        foreach (int who in crew)
        {
            Say(who, Hello[who]);
            last = who;
        }
        Say(NewGuy, Reply[last], 1.2f, last);

        if (crew.Length == 1)
        {
            Say(crew[0], Alone[crew[0]], 0.55f, NewGuy);
            Say(NewGuy, "I should've just let my roommates eat me.", 1.2f, crew[0]);
        }
        else
        {
            // Two chats at most, and with four people everybody is in one.
            var here = new List<Pair>();
            foreach (Pair pair in Pairs)
                if (System.Array.IndexOf(crew, pair.first) >= 0 && System.Array.IndexOf(crew, pair.second) >= 0) here.Insert(dice.Next(here.Count + 1), pair);
            Pair one = here[0];
            Say(one.first, one.says, 0.35f, one.second);
            Say(one.second, one.answers, 1f, one.first);
            int other = here.FindIndex(1, p => p.first != one.first && p.first != one.second && p.second != one.first && p.second != one.second);
            if (other < 0 && here.Count > 1) other = 1;
            if (other > 0)
            {
                Say(here[other].first, here[other].says, 0.35f, here[other].second);
                Say(here[other].second, here[other].answers, 1f, here[other].first);
            }
        }

        time += 1.5f;
        script.sees = time - 0.6f;
        Say(NewGuy, "Why the fuck are people just standing out there?", 0.6f);
        int shrugs = Next();
        Say(shrugs, Shrug[shrugs], 0.8f);
        Say(NewGuy, "That one's got no jaw. He's smiling at me with no fucking jaw.", 0.9f);
        Say(NewGuy, "Nope. Nah. Pull over. I quit.", 0.8f);
        Say(Driver, "...", 0.3f);

        script.panics = time;
        time += 0.4f;
        Say(NewGuy, "PULL OVER! I HAVE A DOG! I HAVE A FUCKING PODCAST!", 0.2f);
        script.jumps = time + 0.9f;
        Say(NewGuy, "FUCK THIS!", 0f);

        time = Mathf.Max(time, script.jumps + 1.6f);        // he lands, and doesn't get up
        int first = Next(), second = Next();
        if (Bare(Behind[first]) == Bare(After[second])) (first, second) = (second, first);      // not the same words twice
        Say(first, Behind[first], 3.2f);        // then wind, and nobody says anything
        Say(second, After[second], 2.2f);

        script.sputters = time;
        time += 3.2f;
        int asks = Next();
        Say(asks, Stopped[asks], 0.2f);
        script.stops = Mathf.Max(time, script.sputters + 6f);
        time = script.stops + 0.9f;
        script.points = time;
        Say(Driver, "...", 1f);
        script.dark = time;
        script.back = time + 1.3f;
        time = script.back + 1.2f;
        int notices = Next();
        Say(notices, Gone[notices], 1.4f);
        script.black = time;
        script.length = time + 4.2f;
        return script;
    }
}

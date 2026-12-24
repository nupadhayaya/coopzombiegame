using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Who comes, from where, and when. This is the first map, The Classic. Every wave is a
// few groups with a pause between them. Change any number here and press Play.
//
// The counts are for four players. Smaller crews get fewer: 40% for one, 60% for two,
// 80% for three. "at" is seconds after the wave starts. If you clear a group early, the
// next one comes sooner.
public static class WavePlan
{
    // The gaps in the fence. Road is the front of the house, where the van is.
    public enum Side { RoadWest, RoadEast, BackWest, BackEast }

    public class Group
    {
        public float at;
        public Side side;
        public int shamblers, crawlers, runners, bloaters, howlers;
    }

    public class Wave
    {
        public string name;
        public string warning;      // what dispatch says while you get ready
        public float prepare;       // seconds to get ready before it
        public Group[] groups;
    }

    public static readonly Wave[] Classic =
    {
        // 20. Slow ones, front only: first one gap, then the other.
        new Wave
        {
            name = "MEET THE NEIGHBORS", warning = "They're coming up the road. Board the front.", prepare = 90f,
            groups = new[]
            {
                new Group { at = 0f, side = Side.RoadWest, shamblers = 6 },
                new Group { at = 16f, side = Side.RoadEast, shamblers = 5 },
                new Group { at = 32f, side = Side.RoadWest, shamblers = 4, crawlers = 1 },
                new Group { at = 48f, side = Side.RoadEast, shamblers = 4 }
            }
        },

        // 25. Everything you boarded is on the wrong side. The first runners.
        new Wave
        {
            name = "BACK DOOR GUESTS", warning = "Behind the house this time. Some of them run.", prepare = 45f,
            groups = new[]
            {
                new Group { at = 0f, side = Side.BackWest, shamblers = 6 },
                new Group { at = 12f, side = Side.BackEast, shamblers = 5, crawlers = 1 },
                new Group { at = 28f, side = Side.BackEast, runners = 3 },
                new Group { at = 38f, side = Side.RoadWest, shamblers = 5 },        // while you're all looking the other way
                new Group { at = 54f, side = Side.BackWest, runners = 3, crawlers = 2 }
            }
        },

        // 30. Bloaters with company, and runners from the other side while you deal with them.
        new Wave
        {
            name = "BIG BACK SEASON", warning = "Both sides. Shoot the fat one from far away.", prepare = 45f,
            groups = new[]
            {
                new Group { at = 0f, side = Side.RoadEast, bloaters = 1, shamblers = 4 },
                new Group { at = 6f, side = Side.RoadWest, shamblers = 5 },
                new Group { at = 24f, side = Side.BackEast, runners = 4 },
                new Group { at = 36f, side = Side.BackWest, bloaters = 1, shamblers = 4 },
                new Group { at = 50f, side = Side.RoadWest, runners = 4 },
                new Group { at = 62f, side = Side.BackWest, crawlers = 4, shamblers = 3 }
            }
        },

        // 35. All four gaps at once, then a Howler to speed everyone up.
        new Wave
        {
            name = "EVERYBODY", warning = "All of them. Every side. Good luck, sweetie.", prepare = 60f,
            groups = new[]
            {
                new Group { at = 0f, side = Side.RoadWest, shamblers = 3 },
                new Group { at = 0f, side = Side.BackEast, shamblers = 3 },
                new Group { at = 3f, side = Side.RoadEast, shamblers = 3 },
                new Group { at = 3f, side = Side.BackWest, shamblers = 3 },
                new Group { at = 20f, side = Side.RoadWest, howlers = 1, shamblers = 3 },
                new Group { at = 32f, side = Side.BackEast, runners = 5 },
                new Group { at = 44f, side = Side.RoadEast, bloaters = 1, shamblers = 3 },
                new Group { at = 46f, side = Side.BackWest, crawlers = 3 },
                new Group { at = 60f, side = Side.RoadWest, runners = 4 },
                new Group { at = 62f, side = Side.BackEast, bloaters = 1, shamblers = 2 }
            }
        }
    };

    // 23. What the van's engine brings while it warms up. Mostly the road, where the van is.
    public static readonly Wave Engine = new Wave
    {
        name = "DINNER BELL",
        groups = new[]
        {
            new Group { at = 0f, side = Side.RoadWest, shamblers = 5 },
            new Group { at = 2f, side = Side.RoadEast, shamblers = 4 },
            new Group { at = 11f, side = Side.RoadEast, runners = 3 },
            new Group { at = 19f, side = Side.RoadWest, bloaters = 1, shamblers = 3 },
            new Group { at = 26f, side = Side.BackEast, runners = 3 },
            new Group { at = 32f, side = Side.RoadEast, shamblers = 4 }
        }
    };

    // Stay too long and they keep coming, a bit worse every time.
    public static Wave Overtime(int number)
    {
        int extra = Mathf.Min(number - Classic.Length, 5);
        var groups = new List<Group>();
        for (int i = 0; i < 8; i++)
        {
            groups.Add(new Group
            {
                at = i * 7f, side = (Side)((i * 3 + number) % 4), shamblers = 3,
                runners = i % 2 == 1 ? 1 + extra / 2 : 0, crawlers = i % 4 == 2 ? 2 : 0,
                bloaters = i == 4 ? 1 : 0, howlers = i == 5 ? 1 : 0
            });
        }
        return new Wave { name = "OVERTIME", warning = "More on the way. Get the gas and get out.", prepare = 45f, groups = groups.ToArray() };
    }

    public static Wave Number(int number) => number <= Classic.Length ? Classic[Mathf.Max(0, number - 1)] : Overtime(number);

    // ---- Turning a wave into a list of who comes when ----

    public struct Arrival
    {
        public float at;
        public Side side;
        public ZombieType type;
    }

    static readonly float[] Share = { 0.4f, 0.6f, 0.8f, 1f };

    public static List<Arrival> For(Wave wave, int players)
    {
        float share = Share[Mathf.Clamp(players, 1, Share.Length) - 1];
        // What's left over from one group counts toward the next, so the total comes out
        // right. The specials start nearly full, so even one player always meets one.
        var owed = new Dictionary<ZombieType, float> { { ZombieType.Bloater, 0.99f }, { ZombieType.Howler, 0.99f }, { ZombieType.Shambler, 0.5f }, { ZombieType.Crawler, 0.5f }, { ZombieType.Runner, 0.5f } };
        var arrivals = new List<Arrival>();
        foreach (Group group in wave.groups)
        {
            // The special one leads, the slow ones follow.
            Add(ZombieType.Howler, group.howlers);
            Add(ZombieType.Bloater, group.bloaters);
            Add(ZombieType.Runner, group.runners);
            Add(ZombieType.Shambler, group.shamblers);
            Add(ZombieType.Crawler, group.crawlers);

            void Add(ZombieType type, int full)
            {
                owed[type] += full * share;
                int count = Mathf.FloorToInt(owed[type] + 0.001f);
                if (full == 0) return;
                owed[type] -= count;
                for (int i = 0; i < count; i++) arrivals.Add(new Arrival { at = group.at, side = group.side, type = type });
            }
        }
        return arrivals.OrderBy(a => a.at).ToList();       // keeps each group in order
    }

    public static bool Uses(Wave wave, Side side)
    {
        foreach (Group group in wave.groups) if (group.side == side) return true;
        return false;
    }
}

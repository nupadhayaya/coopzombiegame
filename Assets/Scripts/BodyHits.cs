using UnityEngine;

// Works out which part of which zombie (or friend) a shot hits, from where its arms, legs and head
// really are on your screen.
public static class BodyHits
{
    struct Zone
    {
        public Bone Part;
        public Vector3 From, To;    // measured from the joint
        public float Radius;
        public int Worth;           // a shot that passes through two parts counts for the better one
    }

    static readonly Zone[] Zones =
    {
        Make(Bone.Head, 0f, 0.11f, 0f, 0.2f, 0.125f, 3),
        Make(Bone.Torso, 0f, 0.14f, 0f, 0.4f, 0.185f, 2),
        Make(Bone.Hips, -0.05f, -0.02f, 0.05f, -0.02f, 0.15f, 2),
        Make(Bone.LegL, 0f, -0.05f, 0f, -0.4f, 0.095f, 1), Make(Bone.LegR, 0f, -0.05f, 0f, -0.4f, 0.095f, 1),
        Make(Bone.ShinL, 0f, 0f, 0f, -0.42f, 0.085f, 1), Make(Bone.ShinR, 0f, 0f, 0f, -0.42f, 0.085f, 1),
        Make(Bone.ArmL, 0f, 0f, 0f, -0.27f, 0.075f, 0), Make(Bone.ArmR, 0f, 0f, 0f, -0.27f, 0.075f, 0),
        Make(Bone.ForeL, 0f, 0f, 0f, -0.36f, 0.07f, 0), Make(Bone.ForeR, 0f, 0f, 0f, -0.36f, 0.07f, 0)
    };

    static Zone Make(Bone part, float x1, float y1, float x2, float y2, float radius, int worth)
    {
        return new Zone { Part = part, From = new Vector3(x1, y1, 0f), To = new Vector3(x2, y2, 0f), Radius = radius, Worth = worth };
    }

    // extra makes everything a bit fatter, for swinging the gun.
    public static Zombie Cast(Vector3 from, Vector3 direction, float range, float extra, out Bone part, out Vector3 point)
    {
        Zombie found = null;
        float nearest = range;
        part = Bone.Torso;
        point = from + direction * range;
        foreach (Zombie zombie in Zombie.Alive)
        {
            if (!Through(zombie.Looks, zombie.transform.position, zombie.Size, from, direction, range, extra, out Bone best, out float where) || where >= nearest) continue;
            nearest = where;
            found = zombie;
            part = best;
            point = from + direction * where;
        }
        return found;
    }

    // The same for teammates, when friendly fire is on.
    public static PlayerHealth CastFriend(PlayerHealth me, Vector3 from, Vector3 direction, float range, out Vector3 point)
    {
        PlayerHealth found = null;
        float nearest = range;
        point = from + direction * range;
        foreach (CrewAnimator crew in CrewAnimator.All)
        {
            if (crew == null || !crew.TryGetComponent(out PlayerHealth friend) || friend == me || !friend.IsUp) continue;
            if (!Through(crew.Looks, crew.transform.position - Vector3.up, 1.06f, from, direction, range, 0f, out Bone _, out float where) || where >= nearest) continue;
            nearest = where;
            found = friend;
            point = from + direction * where;
        }
        return found;
    }

    // feet is where the body stands. where is how far along the shot it was hit.
    static bool Through(BodyLooks looks, Vector3 feet, float size, Vector3 from, Vector3 direction, float range, float extra, out Bone best, out float where)
    {
        best = Bone.Torso;
        where = 0f;
        if (looks == null || looks.Look < 0) return false;

        // Skip the ones nowhere near the shot.
        Vector3 middle = feet + Vector3.up * 0.9f;
        float along = Mathf.Clamp(Vector3.Dot(middle - from, direction), 0f, range);
        if ((from + direction * along - middle).sqrMagnitude > 2.6f) return false;

        int worth = -1;
        foreach (Zone zone in Zones)
        {
            if (zone.Worth <= worth || looks.IsGone(zone.Part)) continue;
            Transform bone = looks.Bones[(int)zone.Part];
            if (!Hits(from, direction, range, bone.TransformPoint(zone.From), bone.TransformPoint(zone.To),
                zone.Radius * size * (zone.Part <= Bone.Torso ? looks.Girth : 1f) + extra, out float at)) continue;
            worth = zone.Worth;
            where = at;
            best = zone.Part;
        }
        return worth >= 0;
    }

    // Does a line pass within radius of the line from a to b?
    static bool Hits(Vector3 from, Vector3 direction, float range, Vector3 a, Vector3 b, float radius, out float at)
    {
        Vector3 bone = b - a;
        Vector3 offset = from - a;
        float bb = Vector3.Dot(bone, bone);
        float bd = Vector3.Dot(bone, direction);
        float bo = Vector3.Dot(bone, offset);
        float od = Vector3.Dot(offset, direction);
        float slant = bb - bd * bd;
        float s = slant < 0.00001f ? 0.5f : Mathf.Clamp01((bo - bd * od) / slant);
        float t = Mathf.Clamp(s * bd - od, 0f, range);
        s = bb < 0.00001f ? 0f : Mathf.Clamp01((bo + t * bd) / bb);
        t = Mathf.Clamp(s * bd - od, 0f, range);

        float miss = (from + direction * t - (a + bone * s)).sqrMagnitude;
        at = Mathf.Max(0f, t - Mathf.Sqrt(Mathf.Max(0f, radius * radius - miss)));
        return miss <= radius * radius;
    }
}

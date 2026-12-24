using UnityEngine;

// The settings the host can change in the crew room, and what each choice does. To add
// your own: add a line to All, a number for it, and a line at the bottom that says what it does.
public static class JobRules
{
    public class Setting
    {
        public string name;
        public string hint;
        public string[] options;
        public int normal;          // which option it starts on
    }

    public const int FriendlyFire = 0;

    public static readonly Setting[] All =
    {
        new Setting { name = "Friendly fire", hint = "Shoves: your bullets knock friends over. Hurts: half damage.", options = new[] { "Off", "Shoves", "Hurts" }, normal = 1 }
    };

    // ---- All the choices fit in one number, which is easy to send and to save ----

    const int Digit = 8;

    public static int Normal
    {
        get
        {
            int packed = 0;
            for (int i = 0; i < All.Length; i++) packed = With(packed, i, All[i].normal);
            return packed;
        }
    }

    public static int Choice(int packed, int which) => Mathf.Clamp(packed / Size(which) % Digit, 0, All[which].options.Length - 1);

    public static int With(int packed, int which, int option) => packed + (option - packed / Size(which) % Digit) * Size(which);

    static int Size(int which)
    {
        int size = 1;
        for (int i = 0; i < which; i++) size *= Digit;
        return size;
    }

    public static int Saved
    {
        get => PlayerPrefs.GetInt("JobSettings", Normal);
        set => PlayerPrefs.SetInt("JobSettings", value);
    }

    // ---- What they do. Test scenes have no crew room, so there it's off ----

    static int Now(int which) => CrewRoom.Instance != null ? Choice(CrewRoom.Instance.Rules, which) : 0;

    public static bool BulletsHitFriends => Now(FriendlyFire) > 0;
    public static bool BulletsHurtFriends => Now(FriendlyFire) == 2;
}

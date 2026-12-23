using UnityEngine;

// Hold F beside a downed teammate to help them up. Alone, hold F to get yourself
// up, once per game. PlayerHealth adds this by itself, only for your own player.
public class ReviveHands : MonoBehaviour
{
    // True while F is busy with a person, so it doesn't also nail planks or pour gas.
    public static bool Busy { get; private set; }

    const float StandStillSpeed = 1.5f;
    const float AskAgain = 0.3f;

    PlayerHealth me;
    PlayerMove move;
    PlayerHealth target;        // who you could help right now
    PlayerHealth helping;       // who you are helping
    float nextAskAt;

    void Awake()
    {
        me = GetComponent<PlayerHealth>();
        move = GetComponent<PlayerMove>();
    }

    void OnDisable() => Busy = false;

    void Update()
    {
        if (!me.IsSpawned) return;

        bool holding = Input.GetKey(KeyCode.F) && !JoinMenu.Paused;
        target = GasRun.GameOver ? null : me.IsUp ? NearestDowned() : me.HasSecondChance ? me : null;
        Busy = holding && (Busy || target != null);     // stays busy until you let go

        bool working = holding && target != null && !move.IsCarrying && move.Velocity.magnitude < StandStillSpeed;
        if (helping != null && (!working || helping != target))
        {
            if (helping.IsSpawned) helping.HelpRpc(false);
            helping = null;
        }
        if (!working) return;

        helping = target;
        if (target.Helper != PlayerHealth.NoOne || Time.time < nextAskAt) return;
        nextAskAt = Time.time + AskAgain;
        target.HelpRpc(true);
    }

    PlayerHealth NearestDowned()
    {
        // Don't switch between two people lying side by side.
        if (helping != null && CanReach(helping)) return helping;

        PlayerHealth nearest = null;
        float best = float.MaxValue;
        foreach (PlayerHealth player in PlayerHealth.All)
        {
            if (!CanReach(player)) continue;
            float distance = Vector3.Distance(player.transform.position, transform.position);
            if (distance >= best) continue;
            best = distance;
            nearest = player;
        }
        return nearest;
    }

    bool CanReach(PlayerHealth player)
    {
        return player != me && player.IsSpawned && player.IsDown
            && Vector3.Distance(player.transform.position, transform.position) <= me.HelpDistance
            && !Physics.Linecast(transform.position, player.transform.position, GameLayers.World, QueryTriggerInteraction.Ignore);
    }

    void OnGUI()
    {
        if (!me.IsSpawned || GasRun.GameOver || JoinMenu.Paused) return;

        foreach (PlayerHealth player in PlayerHealth.All)
            if (player != me && player.IsDown) PointAt(player);

        if (me.IsDead)
        {
            Show("YOU DIDN'T MAKE IT\nA teammate can bring you back at the shop.\nClick to watch someone else.", 0f);
        }
        else if (me.IsDown)
        {
            string hope = me.Helper == me.OwnerClientId ? "Get up..."
                : me.BeingHelped ? "Someone is helping you up"
                : me.HasSecondChance ? "Hold F to get yourself up. You only get one."
                : "Crawl to a teammate.";
            Show("YOU'RE DOWN\n" + hope, me.HelpProgress);
        }
        else if (target != null)
        {
            Show(move.IsCarrying ? "Put that down to help " + target.Name
                : target.BeingHelped && target.Helper != me.OwnerClientId ? target.Name + " is being helped"
                : "Hold F to help " + target.Name + " up", target.HelpProgress);
        }
    }

    static void Show(string text, float progress)
    {
        int lines = text.Split('\n').Length;
        Rect box = new Rect(Screen.width / 2f - 160, Screen.height * 0.36f, 320, 10 + 17 * lines);
        GUI.Box(box, text);
        if (progress <= 0f) return;
        GUI.color = Color.green;
        GUI.DrawTexture(new Rect(box.x, box.yMax + 4, box.width * progress, 6), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    // Shows through walls, so you can find them.
    void PointAt(PlayerHealth player)
    {
        Vector3 spot = move.View.WorldToScreenPoint(player.transform.position);
        if (spot.z <= 0f) return;
        string text = player.Name + " DOWN  " + (player.BeingHelped ? "..." : Mathf.CeilToInt(player.BleedLeft).ToString());
        GUI.color = new Color(1f, 0.55f, 0.5f);
        GUI.Box(new Rect(Mathf.Clamp(spot.x - 70, 0, Screen.width - 140), Mathf.Clamp(Screen.height - spot.y - 12, 0, Screen.height - 24), 140, 24), text);
        GUI.color = Color.white;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Busy = false;
}

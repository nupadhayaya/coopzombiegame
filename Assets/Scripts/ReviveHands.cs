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
        RetroUI.Begin();

        foreach (PlayerHealth player in PlayerHealth.All)
            if (player != me && player.IsDown) PointAt(player);

        if (me.IsDead) RetroHud.Alarm("YOU DIDN'T MAKE IT", "A teammate can bring you back at the shop.\n[LMB] watch someone else", 0f);
        else if (me.IsDown)
        {
            string hope = me.Helper == me.OwnerClientId ? "Get up..."
                : me.BeingHelped ? "Someone is helping you up"
                : me.HasSecondChance ? "Hold [F] to get yourself up. You only get one."
                : "Crawl to a teammate.";
            RetroHud.Alarm("YOU'RE DOWN", hope, me.HelpProgress);
        }
        else if (target != null)
        {
            RetroUI.Prompt(move.IsCarrying ? "Put that down to help " + target.Name
                : target.BeingHelped && target.Helper != me.OwnerClientId ? target.Name + " is being helped"
                : "Hold [F] to help " + target.Name + " up", RetroUI.Green, target.HelpProgress);
        }
    }

    // Shows through walls, so you can find them.
    void PointAt(PlayerHealth player)
    {
        RetroUI.Marker(move.View.WorldToScreenPoint(player.transform.position),
            player.Name + " DOWN " + (player.BeingHelped ? "..." : Mathf.CeilToInt(player.BleedLeft).ToString()), RetroUI.Red);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Busy = false;
}

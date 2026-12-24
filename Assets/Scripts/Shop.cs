using Unity.Netcode;
using UnityEngine;

// Dead Stock, the reaper's stall. Stand next to it and press 1 to 5. The host checks the
// money, so two players can't spend the same dollars.
[RequireComponent(typeof(NetworkObject))]
public class Shop : NetworkBehaviour
{
    [SerializeField] int ammoPrice = 30;
    [SerializeField] int ammoBullets = 24;
    [SerializeField] int medkitPrice = 50;
    [SerializeField] int medkitHealth = 50;
    [SerializeField] int plankPrice = 30;
    [SerializeField] int plankCount = 3;
    [SerializeField] int gasPrice = 75;
    [SerializeField] int bringBackPrice = 125;
    [SerializeField] float useDistance = 3f;

    [Header("Who the reaper stares at")]
    [SerializeField] float keepsWatching = 4.5f;    // whoever got this close first, until they leave
    [SerializeField] float noticesFrom = 14f;       // otherwise the closest person within this

    // The host picks, so everyone sees him look at the same person.
    readonly NetworkVariable<ulong> watching = new NetworkVariable<ulong>(PlayerHealth.NoOne);

    public Transform Watching
    {
        get
        {
            PlayerHealth person = PersonWatched();
            return person != null ? person.transform : null;
        }
    }

    string message = "";
    float messageUntil;

    // Unity runs this once, when you add the script to an object.
    void Reset()
    {
        transform.position = new Vector3(-3.5f, 1f, 3f);
        transform.localScale = new Vector3(1.2f, 2f, 0.8f);
    }

    void Update()
    {
        if (IsSpawned && IsServer) PickWhoToWatch();
        if (!IsSpawned || !IsNear(LocalPlayer())) return;

        if (Input.GetKeyDown(KeyCode.Alpha1))
        {
            if (LocalPlayer().GetComponent<Gun>().IsFullOfAmmo) Show("You can't carry more bullets");
            else BuyAmmoRpc();
        }

        if (Input.GetKeyDown(KeyCode.Alpha2)) BuyMedkitRpc();
        if (Input.GetKeyDown(KeyCode.Alpha3)) BuyPlanksRpc();
        if (SellsGas && Input.GetKeyDown(KeyCode.Alpha4)) BuyGasRpc();
        if (PlayerHealth.FirstDead() != null && Input.GetKeyDown(KeyCode.Alpha5)) BringBackRpc();
    }

    PlayerHealth PersonWatched()
    {
        if (!IsSpawned || watching.Value == PlayerHealth.NoOne) return null;
        foreach (PlayerHealth player in PlayerHealth.All)
            if (player != null && !player.IsDead && player.OwnerClientId == watching.Value) return player;
        return null;
    }

    void PickWhoToWatch()
    {
        PlayerHealth current = PersonWatched();
        float currentDistance = current != null ? HowFar(current) : float.MaxValue;
        if (currentDistance <= keepsWatching) return;       // they were here first

        PlayerHealth closest = null;
        float best = noticesFrom;
        foreach (PlayerHealth player in PlayerHealth.All)
        {
            if (player == null || player.IsDead) continue;
            float distance = HowFar(player);
            if (distance >= best) continue;
            best = distance;
            closest = player;
        }

        // Two people the same distance away shouldn't make him look back and forth.
        if (closest != null && currentDistance <= noticesFrom && best > keepsWatching && currentDistance - best < 0.7f) return;

        ulong pick = closest != null ? closest.OwnerClientId : PlayerHealth.NoOne;
        if (watching.Value != pick) watching.Value = pick;
    }

    float HowFar(PlayerHealth player) => Vector3.Distance(player.transform.position, transform.position);

    [Rpc(SendTo.Server)]
    void BuyAmmoRpc(RpcParams rpcParams = default)
    {
        ulong buyer = rpcParams.Receive.SenderClientId;
        if (!TryGetBuyer(buyer, out NetworkObject player) || !Pay(ammoPrice, buyer)) return;

        player.GetComponent<Gun>().AddAmmoRpc(ammoBullets);
        Reply("Bought bullets", buyer);
    }

    [Rpc(SendTo.Server)]
    void BuyMedkitRpc(RpcParams rpcParams = default)
    {
        ulong buyer = rpcParams.Receive.SenderClientId;
        if (!TryGetBuyer(buyer, out NetworkObject player)) return;

        PlayerHealth health = player.GetComponent<PlayerHealth>();
        if (health.IsFull)
        {
            Reply("You're already at full health", buyer);
            return;
        }

        if (!Pay(medkitPrice, buyer)) return;
        health.Heal(medkitHealth);
        Reply("Patched up", buyer);
    }

    [Rpc(SendTo.Server)]
    void BuyPlanksRpc(RpcParams rpcParams = default)
    {
        ulong buyer = rpcParams.Receive.SenderClientId;
        if (!TryGetBuyer(buyer, out NetworkObject player)) return;
        if (!player.TryGetComponent(out PlankBag bag)) return;

        if (bag.IsFull)
        {
            Reply("You can't carry more planks", buyer);
            return;
        }

        if (!Pay(plankPrice, buyer)) return;
        bag.Add(plankCount);
        Reply("Bought planks", buyer);
    }

    // Only on maps with a van to fill, and only until it's full.
    bool SellsGas => GasRun.Instance != null && GasRun.Instance.StillNeedsGas;

    [Rpc(SendTo.Server)]
    void BuyGasRpc(RpcParams rpcParams = default)
    {
        ulong buyer = rpcParams.Receive.SenderClientId;
        if (!SellsGas || !TryGetBuyer(buyer, out NetworkObject player) || !Pay(gasPrice, buyer)) return;

        // It lands beside the buyer.
        Vector3 spot = player.transform.position - Vector3.up;
        GasRun.Instance.SpawnCan(spot);
        Reply("Your gas can is by your feet.", buyer);
    }

    [Rpc(SendTo.Server)]
    void BringBackRpc(RpcParams rpcParams = default)
    {
        ulong buyer = rpcParams.Receive.SenderClientId;
        PlayerHealth dead = PlayerHealth.FirstDead();
        if (dead == null || !TryGetBuyer(buyer, out NetworkObject player) || !Pay(bringBackPrice, buyer)) return;

        dead.BringBack(SpotBeside(player.transform.position));
        Reply(dead.Name + " is back. No refunds.", buyer);
    }

    // Somewhere to stand next to the buyer, with a floor and no wall in the way.
    static Vector3 SpotBeside(Vector3 buyer)
    {
        for (int i = 0; i < 8; i++)
        {
            Vector3 spot = buyer + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * 1.3f + Vector3.up * 0.1f;
            if (Physics.Linecast(buyer, spot, GameLayers.World, QueryTriggerInteraction.Ignore)) continue;
            if (Physics.CheckCapsule(spot + Vector3.up * 0.5f, spot + Vector3.down * 0.4f, 0.45f, GameLayers.World, QueryTriggerInteraction.Ignore)) continue;
            if (Physics.Raycast(spot, Vector3.down, 1.6f, GameLayers.World, QueryTriggerInteraction.Ignore)) return spot;
        }
        return buyer + Vector3.up * 0.1f;
    }

    bool TryGetBuyer(ulong clientId, out NetworkObject player)
    {
        player = NetworkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client)
            ? client.PlayerObject
            : null;
        return IsNear(player);
    }

    bool Pay(int price, ulong buyer)
    {
        if (TeamCash.Instance != null && TeamCash.Instance.TrySpend(price)) return true;
        Reply("Not enough cash. He just stares.", buyer);
        return false;
    }

    void Reply(string text, ulong clientId)
    {
        ReplyRpc(text, RpcTarget.Single(clientId, RpcTargetUse.Temp));
    }

    [Rpc(SendTo.SpecifiedInParams)]
    void ReplyRpc(string text, RpcParams rpcParams)
    {
        Show(text);
    }

    void Show(string text)
    {
        message = text;
        messageUntil = Time.time + 2.5f;
    }

    NetworkObject LocalPlayer()
    {
        return NetworkManager != null && NetworkManager.LocalClient != null ? NetworkManager.LocalClient.PlayerObject : null;
    }

    bool IsNear(NetworkObject player)
    {
        return player != null && player.GetComponent<PlayerHealth>().IsUp
            && Vector3.Distance(player.transform.position, transform.position) <= useDistance;
    }

    void OnGUI()
    {
        if (JoinMenu.Paused || GasRun.GameOver || !IsSpawned || !IsNear(LocalPlayer())) return;
        RetroUI.Begin();

        var rows = new System.Collections.Generic.List<string>
        {
            "1|" + ammoBullets + " bullets|" + ammoPrice,
            "2|Medkit|" + medkitPrice,
            "3|" + plankCount + " planks|" + plankPrice
        };
        if (SellsGas) rows.Add("4|Gas can|" + gasPrice);
        PlayerHealth dead = PlayerHealth.FirstDead();
        if (dead != null) rows.Add("5|Bring back " + dead.Name.Split(' ')[0] + "|" + bringBackPrice);
        RetroHud.Vending(rows.ToArray(), TeamCash.Instance != null ? TeamCash.Instance.Amount : 0, Time.time < messageUntil ? message : "");
    }
}

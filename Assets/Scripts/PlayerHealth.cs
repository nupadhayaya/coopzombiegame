using Unity.Netcode;
using UnityEngine;

// The host owns every player's health. At zero you go back to the start,
// until downing and reviving are built.
public class PlayerHealth : NetworkBehaviour
{
    [SerializeField] int maxHealth = 100;

    [Header("Being hurt (shares of full health)")]
    [SerializeField] float hurtBelow = 0.6f;            // you start to slow down here
    [SerializeField] float limpBelow = 0.35f;           // and start to limp here
    [SerializeField] float worstAt = 0.1f;              // everything is at its worst here
    [SerializeField] float hurtSpeed = 0.75f;           // share of normal speed at your worst

    readonly NetworkVariable<int> health = new NetworkVariable<int>();

    public int Current => health.Value;
    public bool IsFull => health.Value >= maxHealth;

    // 0 is fine, 1 is almost dead.
    public float Hurt => Mathf.InverseLerp(hurtBelow, worstAt, Share);
    public float Limp => Mathf.InverseLerp(limpBelow, worstAt, Share);
    public float SpeedShare => Mathf.Lerp(1f, hurtSpeed, Hurt);

    float Share => health.Value / (float)maxHealth;

    DamageScreen screen;
    CameraFeel cameraFeel;
    float flash;

    public override void OnNetworkSpawn()
    {
        if (IsServer) health.Value = maxHealth;
        if (!IsOwner) return;

        cameraFeel = GetComponent<CameraFeel>();
        if (!TryGetComponent(out screen)) screen = gameObject.AddComponent<DamageScreen>();
        health.OnValueChanged += OnHealthChanged;
    }

    public override void OnNetworkDespawn()
    {
        health.OnValueChanged -= OnHealthChanged;
    }

    // Only on your own screen.
    void OnHealthChanged(int before, int now)
    {
        int damage = before - now;
        if (damage <= 0) return;

        flash = 1f;
        screen.Hit(damage);
        if (cameraFeel != null) cameraFeel.Hit(damage);
    }

    void Update()
    {
        flash = Mathf.MoveTowards(flash, 0f, 3f * Time.deltaTime);
    }

    // Host only.
    public void TakeDamage(int amount)
    {
        if (!IsServer) return;

        health.Value = Mathf.Max(0, health.Value - amount);
        if (health.Value > 0) return;

        health.Value = maxHealth;
        RespawnRpc();
    }

    // Host only. Back to the start in one piece, for a new game.
    public void StartOver()
    {
        if (!IsServer) return;
        health.Value = maxHealth;
        StartOverRpc();
    }

    [Rpc(SendTo.Owner)]
    void StartOverRpc()
    {
        GetComponent<PlayerMove>().GoToStart();
    }

    // Host only.
    public void Heal(int amount)
    {
        if (IsServer) health.Value = Mathf.Min(maxHealth, health.Value + amount);
    }

    [Rpc(SendTo.Owner)]
    void RespawnRpc()
    {
        GetComponent<PlayerMove>().GoToStart();
        screen.Died();
    }

    void OnGUI()
    {
        if (!IsSpawned || !IsOwner) return;

        // The bar goes from green to red, and flashes white when you're hit.
        Rect box = new Rect(20, Screen.height - 50, 140, 30);
        GUI.Box(box, GUIContent.none);
        Color fill = Color.Lerp(new Color(0.65f, 0.1f, 0.08f), new Color(0.3f, 0.5f, 0.25f), Mathf.InverseLerp(0.2f, 0.7f, Share));
        GUI.color = Color.Lerp(fill, Color.white, flash);
        GUI.DrawTexture(new Rect(box.x + 3, box.y + 3, (box.width - 6) * Share, box.height - 6), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(box.x + 10, box.y + 4, box.width, box.height), "Health " + health.Value);
    }
}
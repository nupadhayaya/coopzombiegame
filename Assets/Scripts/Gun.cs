using Unity.Netcode;
using UnityEngine;

// Left click shoots, R reloads. With no bullets left, left click hits with the gun. The shooter's own screen decides what was hit, so
// aiming feels right with lag. The host checks the shot and applies the damage.
public class Gun : NetworkBehaviour
{
    [SerializeField] Camera aimCamera;
    [SerializeField] Transform muzzle;
    [SerializeField] LineRenderer tracer;

    [Header("Pistol (design doc 7.3)")]
    [SerializeField] int damage = 25;
    [SerializeField] int headshotMultiplier = 2;
    [SerializeField] float range = 60f;
    [SerializeField] float timeBetweenShots = 0.18f;
    [SerializeField] int magazineSize = 12;
    [SerializeField] float reloadTime = 1.2f;

    [Header("Spare bullets")]
    [SerializeField] int startingSpare = 24;
    [SerializeField] int maxSpare = 48;

    [Header("Pistol whip, when you're out")]
    [SerializeField] int whipDamage = 20;
    [SerializeField] float whipRange = 2.2f;
    [SerializeField] float timeBetweenWhips = 0.6f;

    int ammo;
    int spare;
    float nextShotAt;
    float reloadDoneAt = -1f;
    float tracerOffAt;
    float hitMarkerUntil;
    bool lastHitWasHead;
    bool cursorWasLocked;
    float hostNextShotAt;
    PlankBag planks;
    PlayerHealth health;

    public override void OnNetworkSpawn()
    {
        ammo = magazineSize;
        spare = startingSpare;
        tracer.enabled = false;
        planks = GetComponent<PlankBag>();
        health = GetComponent<PlayerHealth>();
    }

    void Update()
    {
        if (!IsSpawned) return;
        if (tracer.enabled && Time.time >= tracerOffAt) tracer.enabled = false;
        if (!IsOwner) return;

        bool reloading = reloadDoneAt > 0f;
        if (reloading && Time.time >= reloadDoneAt)
        {
            int loaded = Mathf.Min(magazineSize - ammo, spare);
            ammo += loaded;
            spare -= loaded;
            reloadDoneAt = -1f;
            reloading = false;
        }

        if (!reloading && spare > 0 && ammo < magazineSize && (ammo == 0 || Input.GetKeyDown(KeyCode.R)))
        {
            reloadDoneAt = Time.time + reloadTime;
            reloading = true;
        }

        // The click that grabs the mouse shouldn't also fire.
        bool locked = Cursor.lockState == CursorLockMode.Locked;
        bool handsFull = !health.IsUp || ReviveHands.Busy || GasRun.HandsBusy  // down, helping someone or pouring gas
            || planks != null && planks.Busy;                                  // or nailing a plank
        if (locked && cursorWasLocked && !reloading && !handsFull && Input.GetMouseButtonDown(0) && Time.time >= nextShotAt)
        {
            if (ammo > 0) Shoot();
            else Whip();
        }
        cursorWasLocked = locked;
    }

    void Shoot()
    {
        ammo--;
        nextShotAt = Time.time + timeBetweenShots;

        Transform cam = aimCamera.transform;
        Vector3 end = cam.position + cam.forward * range;

        if (Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, range,
                GameLayers.ShotMask, QueryTriggerInteraction.Ignore))
        {
            end = hit.point;
            Zombie zombie = hit.collider.GetComponentInParent<Zombie>();
            if (zombie != null && zombie.IsSpawned)
            {
                lastHitWasHead = zombie.IsHead(hit.collider);
                hitMarkerUntil = Time.time + 0.12f;
                HitZombieRpc(zombie.NetworkObject, lastHitWasHead, false, cam.forward);
            }
        }

        ShowTracer(end);
        ShotFiredRpc(end);
    }

    void Whip()
    {
        nextShotAt = Time.time + timeBetweenWhips;

        Transform cam = aimCamera.transform;
        if (!Physics.SphereCast(cam.position, 0.25f, cam.forward, out RaycastHit hit, whipRange,
                GameLayers.ShotMask, QueryTriggerInteraction.Ignore)) return;

        Zombie zombie = hit.collider.GetComponentInParent<Zombie>();
        if (zombie == null || !zombie.IsSpawned) return;

        lastHitWasHead = false;
        hitMarkerUntil = Time.time + 0.12f;
        HitZombieRpc(zombie.NetworkObject, false, true, cam.forward);
    }

    public bool IsFullOfAmmo => spare >= maxSpare;

    // The host calls this after you buy bullets.
    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    public void AddAmmoRpc(int bullets)
    {
        spare = Mathf.Min(maxSpare, spare + bullets);
    }

    // The host calls this for a new game.
    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    public void StartOverRpc()
    {
        ammo = magazineSize;
        spare = startingSpare;
        reloadDoneAt = -1f;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void HitZombieRpc(NetworkObjectReference target, bool headshot, bool whip, Vector3 direction)
    {
        // Allow some slack, because lag can bunch shots together.
        if (Time.time < hostNextShotAt) return;
        hostNextShotAt = Time.time + (whip ? timeBetweenWhips : timeBetweenShots) * 0.5f;

        if (!target.TryGet(out NetworkObject networkObject)) return; // already dead
        if (!networkObject.TryGetComponent(out Zombie zombie)) return;
        if (Vector3.Distance(transform.position, zombie.transform.position) > (whip ? whipRange : range) + 3f) return;

        int amount = whip ? whipDamage : headshot ? damage * headshotMultiplier : damage;
        zombie.TakeDamage(amount, direction.normalized);
    }

    [Rpc(SendTo.NotMe, InvokePermission = RpcInvokePermission.Owner)]
    void ShotFiredRpc(Vector3 end)
    {
        ShowTracer(end);
    }

    void ShowTracer(Vector3 end)
    {
        tracer.SetPosition(0, muzzle.position);
        tracer.SetPosition(1, end);
        tracer.enabled = true;
        tracerOffAt = Time.time + 0.04f;
    }

    void OnGUI()
    {
        if (JoinMenu.Paused || !IsSpawned || !IsOwner) return;

        bool hit = Time.time < hitMarkerUntil;
        GUI.color = !hit ? Color.white : lastHitWasHead ? Color.red : Color.yellow;
        float size = hit ? 10f : 5f;
        GUI.DrawTexture(new Rect((Screen.width - size) / 2f, (Screen.height - size) / 2f, size, size),
            Texture2D.whiteTexture);
        GUI.color = Color.white;

        string label = reloadDoneAt > 0f ? "Reloading..." : ammo + spare == 0 ? "OUT (click to hit)" : "Ammo " + ammo + " / " + spare;
        GUI.Box(new Rect(Screen.width - 160, Screen.height - 50, 140, 30), label);
    }
}
using Unity.Netcode;
using UnityEngine;

// Left click shoots, right click aims, R reloads. With no bullets left, left click hits
// with the gun. The shooter's own screen decides what was hit, so aiming feels right with
// lag. The host checks the shot and applies the damage.
public class Gun : NetworkBehaviour
{
    [SerializeField] Camera aimCamera;
    [SerializeField] Transform muzzle;
    [SerializeField] LineRenderer tracer;

    [Header("Pistol (design doc 7.3)")]
    [SerializeField] int damage = 25;
    [SerializeField] float range = 60f;
    [SerializeField] float timeBetweenShots = 0.18f;
    [SerializeField] int magazineSize = 12;
    [SerializeField] float reloadTime = 1.2f;

    [Header("Aiming (hold right click)")]
    [SerializeField] float aimSeconds = 0.16f;
    [SerializeField] float viewKick = 1.3f;         // degrees the view jumps with each shot
    [SerializeField] float aimedViewKick = 0.8f;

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
    PlayerMove move;
    CameraFeel cameraFeel;
    CrewAnimator crew;      // the character others see
    GunView view;           // your own hands

    public float Aiming { get; private set; }       // 0 to 1
    public bool Reloading => reloadDoneAt > 0f;
    public float ReloadShare => Reloading ? Mathf.Clamp01(1f - (reloadDoneAt - Time.time) / reloadTime) : 0f;
    public bool IsEmpty => ammo == 0;

    // The hands move the gun, so they say where the end of it is.
    public void MuzzleIsAt(Vector3 place) => muzzle.position = place;

    public override void OnNetworkSpawn()
    {
        ammo = magazineSize;
        spare = startingSpare;
        tracer.enabled = false;
        planks = GetComponent<PlankBag>();
        health = GetComponent<PlayerHealth>();
        move = GetComponent<PlayerMove>();
        cameraFeel = GetComponent<CameraFeel>();
        crew = GetComponent<CrewAnimator>();
        view = GetComponentInChildren<GunView>(true);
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
            ReloadRpc();
        }

        // The click that grabs the mouse shouldn't also fire.
        bool locked = Cursor.lockState == CursorLockMode.Locked;
        bool handsFull = !health.IsUp || move.KnockedDown || ReviveHands.Busy || GasRun.HandsBusy  // down, helping someone or pouring gas
            || planks != null && planks.Busy;                                  // or nailing a plank
        if (locked && cursorWasLocked && !reloading && !handsFull && Input.GetMouseButtonDown(0) && Time.time >= nextShotAt)
        {
            if (ammo > 0) Shoot();
            else Whip();
        }
        cursorWasLocked = locked;

        bool aim = locked && !reloading && !handsFull && !move.IsCarrying && !move.Traversing && Input.GetMouseButton(1);
        Aiming = Mathf.MoveTowards(Aiming, aim ? 1f : 0f, Time.deltaTime / aimSeconds);
    }

    void Shoot()
    {
        ammo--;
        nextShotAt = Time.time + timeBetweenShots;

        Transform cam = aimCamera.transform;
        Vector3 end = cam.position + cam.forward * range;
        float reach = range;

        // Bodies on the floor bleed too, but they don't stop a bullet meant for something behind them.
        bool wall = Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, range, GameLayers.World, QueryTriggerInteraction.Ignore);
        if (wall)
        {
            reach = hit.distance;
            end = hit.point;
        }

        Zombie zombie = BodyHits.Cast(cam.position, cam.forward, reach, 0f, out Bone part, out Vector3 point);
        Vector3 friendPoint = end;
        PlayerHealth friend = JobRules.BulletsHitFriends
            ? BodyHits.CastFriend(health, cam.position, cam.forward, zombie != null ? Vector3.Distance(cam.position, point) : reach, out friendPoint) : null;
        if (friend != null)
        {
            end = friendPoint;
            if (JobRules.BulletsHurtFriends) Effects.Blood(end, cam.forward, 1f);
            HitFriendRpc(friend.NetworkObject, cam.forward);
        }
        else if (zombie != null && zombie.IsSpawned)
        {
            end = point;
            lastHitWasHead = part == Bone.Head;
            hitMarkerUntil = Time.time + 0.12f;
            zombie.ShowHit(part, point, cam.forward, false);
            HitZombieRpc(zombie.NetworkObject, (byte)part, zombie.Looks.Bones[(int)part].InverseTransformPoint(point), false, cam.forward);
        }
        else if (Physics.Raycast(cam.position, cam.forward, out RaycastHit corpse, reach, 1 << GameLayers.Body, QueryTriggerInteraction.Ignore)
            && corpse.collider.TryGetComponent(out ZombieBody _)) Effects.Blood(corpse.point, cam.forward, 0.8f);
        else if (wall) Effects.BulletHole(hit);

        ShowTracer(end);
        if (view != null) view.Fire();
        if (crew != null) crew.Fire();
        if (cameraFeel != null) cameraFeel.Kick(Mathf.Lerp(viewKick, aimedViewKick, Aiming));
        ShotFiredRpc(end);
    }

    void Whip()
    {
        nextShotAt = Time.time + timeBetweenWhips;
        if (view != null) view.Whip();

        Transform cam = aimCamera.transform;
        float reach = Physics.Raycast(cam.position, cam.forward, out RaycastHit wall, whipRange, GameLayers.World, QueryTriggerInteraction.Ignore)
            ? wall.distance : whipRange;
        Zombie zombie = BodyHits.Cast(cam.position, cam.forward, reach, 0.2f, out Bone part, out Vector3 point);
        if (zombie == null || !zombie.IsSpawned) return;

        lastHitWasHead = false;
        hitMarkerUntil = Time.time + 0.12f;
        zombie.ShowHit(part, point, cam.forward, true);
        HitZombieRpc(zombie.NetworkObject, (byte)part, zombie.Looks.Bones[(int)part].InverseTransformPoint(point), true, cam.forward);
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
    void HitZombieRpc(NetworkObjectReference target, byte part, Vector3 spot, bool whip, Vector3 direction)
    {
        // Allow some slack, because lag can bunch shots together.
        if (Time.time < hostNextShotAt) return;
        hostNextShotAt = Time.time + (whip ? timeBetweenWhips : timeBetweenShots) * 0.5f;

        if (!target.TryGet(out NetworkObject networkObject)) return; // already dead
        if (!networkObject.TryGetComponent(out Zombie zombie)) return;
        if (Vector3.Distance(transform.position, zombie.transform.position) > (whip ? whipRange : range) + 3f) return;

        if (part >= BodyRig.Bones) return;
        zombie.TakeHit((Bone)part, whip ? whipDamage : damage, Vector3.ClampMagnitude(spot, 1f), direction.normalized, whip, OwnerClientId);
    }

    // Friendly fire. What it does is one of the settings in the crew room.
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void HitFriendRpc(NetworkObjectReference target, Vector3 direction)
    {
        if (!JobRules.BulletsHitFriends || Time.time < hostNextShotAt) return;
        hostNextShotAt = Time.time + timeBetweenShots * 0.5f;
        if (!target.TryGet(out NetworkObject friend) || !friend.TryGetComponent(out PlayerHealth hurt)) return;
        if (Vector3.Distance(transform.position, friend.transform.position) > range + 3f) return;
        if (JobRules.BulletsHurtFriends) hurt.TakeDamage(Mathf.RoundToInt(damage * 0.5f));
        else hurt.Shove(direction);
    }

    [Rpc(SendTo.NotMe, InvokePermission = RpcInvokePermission.Owner)]
    void ShotFiredRpc(Vector3 end)
    {
        ShowTracer(end);
        if (crew != null) crew.Fire();
    }

    [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Owner)]
    void ReloadRpc()
    {
        if (crew != null) crew.Reload(reloadTime);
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
        if (JoinMenu.Paused || GasRun.GameOver || !IsSpawned || !IsOwner || health.IsDead) return;
        RetroUI.Begin();
        if (health.IsUp) RetroHud.Crosshair(Mathf.Clamp01(move.Velocity.magnitude / 7f), Aiming, hitMarkerUntil - Time.time, lastHitWasHead);
        RetroHud.Ammo(ammo, magazineSize, spare, Reloading ? Mathf.Max(ReloadShare, 0.01f) : 0f);
    }
}

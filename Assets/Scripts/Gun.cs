using Unity.Netcode;
using UnityEngine;

// Left click shoots, R reloads. The shooter's own screen decides what was hit, so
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

    int ammo;
    float nextShotAt;
    float reloadDoneAt = -1f;
    float tracerOffAt;
    float hitMarkerUntil;
    bool lastHitWasHead;
    bool cursorWasLocked;
    float hostNextShotAt;

    public override void OnNetworkSpawn()
    {
        ammo = magazineSize;
        tracer.enabled = false;
    }

    void Update()
    {
        if (!IsSpawned) return;
        if (tracer.enabled && Time.time >= tracerOffAt) tracer.enabled = false;
        if (!IsOwner) return;

        bool reloading = reloadDoneAt > 0f;
        if (reloading && Time.time >= reloadDoneAt)
        {
            ammo = magazineSize;
            reloadDoneAt = -1f;
            reloading = false;
        }

        if (!reloading && ammo < magazineSize && (ammo == 0 || Input.GetKeyDown(KeyCode.R)))
        {
            reloadDoneAt = Time.time + reloadTime;
            reloading = true;
        }

        // The click that grabs the mouse shouldn't also fire.
        bool locked = Cursor.lockState == CursorLockMode.Locked;
        if (locked && cursorWasLocked && !reloading && Input.GetMouseButtonDown(0) && Time.time >= nextShotAt)
            Shoot();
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
                HitZombieRpc(zombie.NetworkObject, lastHitWasHead, cam.forward);
            }
        }

        ShowTracer(end);
        ShotFiredRpc(end);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    void HitZombieRpc(NetworkObjectReference target, bool headshot, Vector3 direction)
    {
        // Allow some slack, because lag can bunch shots together.
        if (Time.time < hostNextShotAt) return;
        hostNextShotAt = Time.time + timeBetweenShots * 0.5f;

        if (!target.TryGet(out NetworkObject networkObject)) return; // already dead
        if (!networkObject.TryGetComponent(out Zombie zombie)) return;
        if (Vector3.Distance(transform.position, zombie.transform.position) > range + 3f) return;

        zombie.TakeDamage(headshot ? damage * headshotMultiplier : damage, direction.normalized);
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
        if (!IsSpawned || !IsOwner) return;

        bool hit = Time.time < hitMarkerUntil;
        GUI.color = !hit ? Color.white : lastHitWasHead ? Color.red : Color.yellow;
        float size = hit ? 10f : 5f;
        GUI.DrawTexture(new Rect((Screen.width - size) / 2f, (Screen.height - size) / 2f, size, size),
            Texture2D.whiteTexture);
        GUI.color = Color.white;

        string label = reloadDoneAt > 0f ? "Reloading..." : "Ammo " + ammo + " / " + magazineSize;
        GUI.Box(new Rect(Screen.width - 160, Screen.height - 50, 140, 30), label);
    }
}

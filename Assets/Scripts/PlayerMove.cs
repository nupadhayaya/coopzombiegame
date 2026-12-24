using Unity.Netcode;
using UnityEngine;

// Goes on the Player prefab. Needs a CharacterController, a NetworkObject,
// and a NetworkTransform whose authority is set to the owning client.
[RequireComponent(typeof(CharacterController))]
public class PlayerMove : NetworkBehaviour
{
    [Header("Movement (design doc 4.5)")]
    [SerializeField] float runSpeed = 5.2f;
    [SerializeField] float jumpHeight = 0.8f;
    [SerializeField] float gravity = -20f;
    [SerializeField] float carrySpeed = 4.4f;
    [SerializeField] float crawlSpeed = 0.9f;       // when you're down
    [SerializeField] float accelerate = 26f;        // lower feels heavier
    [SerializeField] float brake = 38f;             // higher stops sooner
    [SerializeField] float sprintBuildUp = 8f;      // from running up to a sprint
    [SerializeField] float turnGrip = 45f;          // how fast you stop drifting sideways after a turn
    [SerializeField, Range(0f, 1f)] float turnKeep = 0.75f;     // share of your speed you take around a corner
    [SerializeField] float sidewaysSpeed = 0.9f;    // share of full speed
    [SerializeField] float backwardSpeed = 0.75f;
    [SerializeField] float aimingSpeed = 0.55f;     // share of full speed while you aim
    [SerializeField] float airAcceleration = 8f;   // low, so jumps keep their speed

    [Header("Sprint (hold Left Shift)")]
    [SerializeField] float sprintSpeed = 7f;
    [SerializeField] float sprintSeconds = 4f;          // full bar to empty
    [SerializeField] float limpSprintDrain = 3f;        // times faster at your worst limp
    [SerializeField] float staminaRefillSeconds = 7f;   // empty to full
    [SerializeField] float staminaRefillDelay = 1.2f;
    [SerializeField] float tiredUntil = 0.35f;           // after emptying it, wait for this much

    [Header("What moves cost (1 is the whole bar)")]
    [SerializeField] float jumpCost = 0.12f;
    [SerializeField] float slideCost = 0.15f;
    [SerializeField] float vaultCost = 0.18f;
    [SerializeField] float tiredSpeed = 0.8f;           // share of normal speed when worn out
    [SerializeField] float tiredVaultTime = 1.5f;       // times longer when worn out

    [Header("Landing")]
    [SerializeField] float hardLanding = 5.5f;          // falling faster than this costs you speed
    [SerializeField] float hardLandingSpeedKept = 0.35f;

    [Header("Slide (tap C for a dash, hold C to keep sliding)")]
    [SerializeField] float slidePeakSpeed = 6f;
    [SerializeField] float slideAcceleration = 14f; // how hard the slide kicks off
    [SerializeField] float slideStartFriction = 3.5f;
    [SerializeField] float slideEndFriction = 9f;   // friction builds up to this
    [SerializeField] float slideEndSpeed = 3f;      // slower than this, you stand up
    [SerializeField] float slideMinTime = 0.15f;    // shortest slide, from a quick tap
    [SerializeField] float slideMaxTime = 0.6f;   // longest slide, however long you hold
    [SerializeField] float slideCooldown = 0.8f;
    [SerializeField] float slideSteering = 110f;    // degrees per second

    [Header("Getting up (quick after a tap, slow after a full slide)")]
    [SerializeField] float quickGetUpTime = 0.15f;
    [SerializeField] float slowGetUpTime = 0.3f;
    [SerializeField] float slowGetUpAcceleration = 18f;

    [Header("Vault (Space, facing something low and thin)")]
    [SerializeField] float lowestObstacle = 0.45f;  // anything lower is just a step
    [SerializeField] float highestVault = 1.15f;
    [SerializeField] float obstacleReach = 0.8f;
    [SerializeField] float vaultTime = 0.6f;

    [Header("Look")]
    [SerializeField] Camera playerCamera;   // child camera, disabled in the prefab
    [SerializeField] float mouseSensitivity = 2f;

    [Header("Carrying")]
    [SerializeField] float reach = 3f;
    
    [Header("Throwing (hold right click)")]
    [SerializeField] float minThrowSpeed = 4f;
    [SerializeField] float maxThrowSpeed = 11f;
    [SerializeField] float fullThrowTime = 0.7f;
    float throwHeldAt = -1f;
    float knockedUntil = -1f;

    CharacterController controller;
    CarryBox carried;
    float pitch;
    float watchYaw;
    float verticalSpeed;
    Vector3 planarVelocity;     // movement along the ground
    float stamina = 1f;         // 0 to 1
    bool tired;
    float refillStaminaAt;
    float airTime;

    const float InputMemory = 0.2f;
    const float GroundGrace = 0.1f;

    bool sliding;
    bool slideKicking;          // still speeding up
    float slideTimer;           // how long this slide has lasted
    float slidePressedAt = -10f;
    float slideReadyAt;
    float getUpTime;
    float getUpAcceleration;
    float getUpUntil;

    CameraFeel cameraFeel;
    PlayerHealth health;
    Gun gun;
    bool wasGrounded = true;

    // While vaulting, we move the player along a path ourselves.
    bool traversing;
    float traverseTimer;
    float traverseTime;
    float exitSpeed;
    Vector3 pathStart, pathMiddle, pathEnd, pathForward;

    // CameraFeel reads these.
    public Camera View => playerCamera;
    public float Pitch => pitch;
    public float WatchYaw => watchYaw;              // where a dead player looks
    public Vector3 Velocity => planarVelocity;
    public bool Grounded => wasGrounded;
    public bool Sliding => sliding;
    public bool Sprinting { get; private set; }
    public bool Traversing => traversing;
    public bool IsCarrying => carried != null;
    public CarryBox Carried => carried;
    public float Tiredness => 1f - stamina;
    public bool Tired => tired;
    public float SlideCameraTime => sliding || getUpTime <= 0f ? quickGetUpTime : getUpTime;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (!TryGetComponent(out cameraFeel)) cameraFeel = gameObject.AddComponent<CameraFeel>();
        health = GetComponent<PlayerHealth>();
        gun = GetComponent<Gun>();
    }

    public override void OnNetworkSpawn()
    {
        // Off while we move the player, and it stays off on other people's copies.
        controller.enabled = false;
        playerCamera.enabled = IsOwner;

        if (!IsOwner) return;

        // You hear from where you stand, not from the scene's own camera.
        foreach (AudioListener ears in FindObjectsByType<AudioListener>()) ears.enabled = false;
        if (!playerCamera.TryGetComponent(out AudioListener mine)) mine = playerCamera.gameObject.AddComponent<AudioListener>();
        mine.enabled = true;

        GoToStart();
        SetCursorLocked(true);
    }

    // Players are spread out so they don't appear inside each other.
    public void GoToStart() => GoTo(CrewRoom.Instance != null ? CrewRoom.Instance.StartSpot(OwnerClientId) : new Vector3(OwnerClientId % 4 * 1.5f, 1.1f, 0f));

    public void GoTo(Vector3 place)
    {
        if (sliding) EndSlide();
        traversing = false;
        planarVelocity = Vector3.zero;
        verticalSpeed = 0f;
        stamina = 1f;
        tired = false;

        // The controller has to be off while we move the player.
        controller.enabled = false;
        transform.position = place;
        controller.enabled = true;
    }

    public override void OnNetworkDespawn()
    {
        if (!IsOwner) return;
        SetCursorLocked(false);

        // Back to the crew room, where the scene's own camera does the listening.
        foreach (AudioListener ears in FindObjectsByType<AudioListener>())
            if (!ears.transform.IsChildOf(transform)) ears.enabled = true;
    }

    void Update()
    {
        if (!IsSpawned || !IsOwner) return;

        // Esc opens the menu (see JoinMenu). A click takes the mouse back if it got loose.
        if (!JoinMenu.Paused && Input.GetMouseButtonDown(0)) SetCursorLocked(true);

        if (Cursor.lockState == CursorLockMode.Locked) Look();
        Move();
        if (JoinMenu.Paused || !health.IsUp || KnockedDown) return;
        if (Input.GetKeyDown(KeyCode.E)) ToggleCarry();
        UpdateThrow();
    }

    void Look()
    {
        float turn = Input.GetAxis("Mouse X") * mouseSensitivity;
        if (health.IsDead) watchYaw += turn;    // you look around, your body doesn't
        else
        {
            transform.Rotate(0f, turn, 0f);
            watchYaw = transform.eulerAngles.y;
        }
        pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * mouseSensitivity, -85f, 85f);
        playerCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    void Move()
    {
        if (traversing)
        {
            Traverse();
            return;
        }

        Vector3 input = transform.right * Input.GetAxisRaw("Horizontal")
                      + transform.forward * Input.GetAxisRaw("Vertical");
        input = JoinMenu.Paused ? Vector3.zero : Vector3.ClampMagnitude(input, 1f);

        if (health.IsDead || health.BeingHelped || KnockedDown) input = Vector3.zero;
        if (sliding && !health.IsUp) EndSlide();

        airTime = controller.isGrounded ? 0f : airTime + Time.deltaTime;
        bool grounded = airTime < GroundGrace;

        if (controller.isGrounded && !wasGrounded)
        {
            cameraFeel.Land(-verticalSpeed);
            if (-verticalSpeed > hardLanding) planarVelocity *= hardLandingSpeedKept;
        }
        wasGrounded = controller.isGrounded;

        // Remember the press briefly, and while C is held in the air, so a slide
        // starts the moment you land.
        if (Input.GetKeyDown(KeyCode.C) || (!grounded && Input.GetKey(KeyCode.C)))
            slidePressedAt = Time.time;

        Sprinting = UpdateSprint(input);

        // Space goes over something low in front of you. Otherwise it's a jump.
        if (grounded && health.IsUp && !KnockedDown && carried == null && Input.GetKeyDown(KeyCode.Space) && TryStartVault(input)) return;

        if (!sliding && CanStartSlide(input, grounded)) StartSlide(input);

        if (sliding)
        {
            Slide(input, grounded);
        }
        else
        {
            float topSpeed = carried != null ? carrySpeed : Sprinting ? sprintSpeed : runSpeed;
            if (tired) topSpeed *= tiredSpeed;
            topSpeed *= health.SpeedShare * cameraFeel.LimpShare; // slower the more hurt you are
            if (gun != null) topSpeed *= Mathf.Lerp(1f, aimingSpeed, gun.Aiming);
            if (!health.IsUp) topSpeed = crawlSpeed;
            Vector3 wanted = input * (topSpeed * DirectionShare(input));
            planarVelocity = Steer(planarVelocity, wanted, grounded);
        }

        if (controller.isGrounded && verticalSpeed < 0f) verticalSpeed = -2f; // stay on the floor

        if (grounded && !tired && health.IsUp && !KnockedDown && Input.GetKeyDown(KeyCode.Space))
        {
            Spend(jumpCost);
            if (sliding) EndSlide(); // jumping out of a slide keeps its speed
            verticalSpeed = Mathf.Sqrt(jumpHeight * -2f * gravity);
            airTime = GroundGrace;
        }

        verticalSpeed += gravity * Time.deltaTime;
        controller.Move((planarVelocity + Vector3.up * verticalSpeed) * Time.deltaTime);
    }

    // Your feet grip the floor: speed in the old direction dies almost at once, and most
    // of it goes into the new one. That's what lets you take a hallway corner.
    Vector3 Steer(Vector3 speed, Vector3 wanted, bool grounded)
    {
        float change = Acceleration(wanted, grounded) * Time.deltaTime;
        if (!grounded || KnockedDown || wanted.sqrMagnitude < 0.01f) return Vector3.MoveTowards(speed, wanted, change);

        Vector3 way = wanted.normalized;
        float along = Vector3.Dot(speed, way);
        Vector3 drift = speed - way * along;
        Vector3 left = Vector3.MoveTowards(drift, Vector3.zero, turnGrip * Time.deltaTime);
        float top = wanted.magnitude;
        if (along < top) along = Mathf.Min(top, along + (drift.magnitude - left.magnitude) * turnKeep);
        along = Mathf.MoveTowards(along, top, along < 0f || along > top ? brake * Time.deltaTime : change);
        return way * along + left;
    }

    // A Bloater went off next to you. You land on your back and slide a little.
    public bool KnockedDown => Time.time < knockedUntil;

    public void Knock(Vector3 push, float seconds)
    {
        if (sliding) EndSlide();
        if (traversing) return;
        DropCarried();
        planarVelocity = push;
        verticalSpeed = 2.5f;
        knockedUntil = Time.time + seconds;
        cameraFeel.Hit(20);
    }

    // People are slower sideways and backwards.
    float DirectionShare(Vector3 input)
    {
        float forward = Vector3.Dot(input, transform.forward);
        float sideways = Mathf.Abs(Vector3.Dot(input, transform.right));
        float share = Mathf.Lerp(1f, sidewaysSpeed, sideways);
        return forward < 0f ? Mathf.Lerp(share, backwardSpeed, -forward) : share;
    }

    float Acceleration(Vector3 wanted, bool grounded)
    {
        if (KnockedDown) return 9f;
        if (!grounded) return airAcceleration;
        if (Time.time < getUpUntil) return getUpAcceleration;
        if (wanted.sqrMagnitude < 0.01f) return brake;
        // The last bit of speed, from a run to a sprint, takes longer to build.
        return Sprinting && planarVelocity.magnitude > runSpeed * 0.95f ? sprintBuildUp : accelerate;
    }

    // Looks for something low and thin in front of you, with floor behind it.
    bool TryStartVault(Vector3 input)
    {
        // Pushing backwards or sideways means you want a normal jump.
        if (input.sqrMagnitude > 0.01f && Vector3.Dot(input, transform.forward) < 0.3f) return false;

        const int world = ~((1 << GameLayers.Player) | (1 << GameLayers.Zombie) | (1 << GameLayers.Body) | (1 << 2));
        Vector3 forward = transform.forward;
        float halfHeight = controller.height * 0.5f;
        float feet = transform.position.y - halfHeight;
        float reachForward = controller.radius + obstacleReach + planarVelocity.magnitude * 0.06f;

        // 1. Is there something in front, at shin or waist height?
        RaycastHit wall = default;
        bool found = false;
        for (float height = 0.35f; height < highestVault && !found; height += 0.35f)
        {
            Vector3 from = new Vector3(transform.position.x, feet + height, transform.position.z);
            found = Physics.Raycast(from, forward, out wall, reachForward, world, QueryTriggerInteraction.Ignore)
                && Mathf.Abs(wall.normal.y) < 0.3f;
        }
        if (!found || wall.rigidbody != null) return false;

        // 2. Where is its top?
        Vector3 above = wall.point + forward * 0.15f;
        above.y = feet + highestVault + 0.4f;
        if (!Physics.Raycast(above, Vector3.down, out RaycastHit top, highestVault + 0.4f, world, QueryTriggerInteraction.Ignore)) return false;
        float obstacleHeight = top.point.y - feet;
        if (top.normal.y < 0.7f || obstacleHeight < lowestObstacle || obstacleHeight > highestVault) return false;

        // 3. Is there floor right behind it, and room to land?
        Vector3 beyond = wall.point + forward * (controller.radius + 0.75f);
        Vector3 dropFrom = new Vector3(beyond.x, top.point.y + 0.3f, beyond.z);
        if (!Physics.Raycast(dropFrom, Vector3.down, out RaycastHit floor, obstacleHeight + 1.5f, world, QueryTriggerInteraction.Ignore)) return false;
        if (top.point.y - floor.point.y < lowestObstacle * 0.8f) return false; // too deep to clear
        Vector3 end = floor.point + Vector3.up * (halfHeight + 0.05f);
        if (!HasRoom(end, world)) return false;

        if (sliding) EndSlide();
        traversing = true;
        traverseTimer = 0f;
        pathForward = forward;
        pathStart = transform.position;
        pathEnd = end;

        // Passes just over the top. A run-up helps, and being worn out makes it a struggle.
        float speed = planarVelocity.magnitude;
        Vector3 peak = (pathStart + pathEnd) * 0.5f;
        peak.y = top.point.y + halfHeight * 0.9f;
        pathMiddle = peak * 2f - (pathStart + pathEnd) * 0.5f;
        traverseTime = vaultTime * Mathf.Lerp(1.25f, 0.9f, speed / sprintSpeed) * (tired ? tiredVaultTime : 1f);
        exitSpeed = Mathf.Max(speed * 0.6f, runSpeed * 0.4f);
        Spend(vaultCost);

        controller.enabled = false;
        return true;
    }

    bool HasRoom(Vector3 center, int mask)
    {
        float radius = controller.radius * 0.85f;
        Vector3 offset = Vector3.up * (controller.height * 0.5f - radius);
        return !Physics.CheckCapsule(center - offset, center + offset, radius, mask, QueryTriggerInteraction.Ignore);
    }

    void Traverse()
    {
        traverseTimer += Time.deltaTime;
        float t = Mathf.Clamp01(traverseTimer / traverseTime);

        // Slow to push off, quick over the top.
        float eased = Mathf.Lerp(t, t * t * (3f - 2f * t), 0.6f);
        Vector3 a = Vector3.Lerp(pathStart, pathMiddle, eased);
        Vector3 b = Vector3.Lerp(pathMiddle, pathEnd, eased);
        transform.position = Vector3.Lerp(a, b, eased);

        if (t < 1f) return;

        traversing = false;
        controller.enabled = true;
        planarVelocity = pathForward * exitSpeed;
        verticalSpeed = -2f;
        airTime = 0f;
        wasGrounded = true;
        cameraFeel.Land(5f);
    }

    // Uses up stamina while sprinting and refills it after a short rest.
    bool UpdateSprint(Vector3 input)
    {
        bool sprinting = Input.GetKey(KeyCode.LeftShift)
            && carried == null
            && health.IsUp
            && !sliding
            && !tired
            && (gun == null || gun.Aiming < 0.2f)
            && Vector3.Dot(input, transform.forward) > 0.3f; // forwards only

        if (sprinting)
        {
            // Forcing a bad leg to run wears you out, more the worse it is.
            float drain = Mathf.Lerp(1f, limpSprintDrain, health.Limp);
            stamina -= Time.deltaTime / sprintSeconds * drain;
            refillStaminaAt = Time.time + staminaRefillDelay;
            if (stamina <= 0f) tired = true;
        }
        else if (Time.time >= refillStaminaAt)
        {
            stamina += Time.deltaTime / staminaRefillSeconds;
            if (stamina >= tiredUntil) tired = false;
        }

        stamina = Mathf.Clamp01(stamina);
        return sprinting;
    }

    void Spend(float amount)
    {
        stamina = Mathf.Clamp01(stamina - amount);
        refillStaminaAt = Time.time + staminaRefillDelay;
        if (stamina <= 0f) tired = true;
    }

    bool CanStartSlide(Vector3 input, bool grounded)
    {
        return grounded
            && carried == null
            && !tired
            && health.IsUp
            && health.Limp <= 0f                            // not on a bad leg
            && input.sqrMagnitude > 0.01f
            && planarVelocity.magnitude > runSpeed * 0.75f // you need a run-up
            && Time.time - slidePressedAt < InputMemory
            && Time.time >= slideReadyAt;
    }

    void StartSlide(Vector3 input)
    {
        sliding = true;
        slideKicking = true;
        slideTimer = 0f;
        slidePressedAt = -10f;
        Spend(slideCost);

        // Carry over your current speed, pointed where you're moving.
        planarVelocity = input.normalized * Mathf.Clamp(planarVelocity.magnitude, slideEndSpeed, slidePeakSpeed);
    }

    void Slide(Vector3 input, bool grounded)
    {
        slideTimer += Time.deltaTime;
        float speed = planarVelocity.magnitude;

        if (slideKicking)
        {
            speed = Mathf.MoveTowards(speed, slidePeakSpeed, slideAcceleration * Time.deltaTime);
            if (speed >= slidePeakSpeed) slideKicking = false;
        }
        else
        {
            // Glides at first, then brakes harder the longer you hold.
            float friction = Mathf.Lerp(slideStartFriction, slideEndFriction, slideTimer / slideMaxTime);
            speed = Mathf.MoveTowards(speed, 0f, friction * Time.deltaTime);
        }

        Vector3 direction = planarVelocity.normalized;
        if (input.sqrMagnitude > 0.01f)
            direction = Vector3.RotateTowards(direction, input.normalized,
                slideSteering * Mathf.Deg2Rad * Time.deltaTime, 0f);
        planarVelocity = direction * speed;

        bool released = !Input.GetKey(KeyCode.C) && slideTimer >= slideMinTime;
        bool usedUp = slideTimer >= slideMaxTime || (!slideKicking && speed <= slideEndSpeed);
        if (released || usedUp || !grounded) EndSlide();
    }

    void EndSlide()
    {
        sliding = false;
        slideReadyAt = Time.time + slideCooldown;

        // 0 after a quick tap, 1 after a full slide.
        float used = Mathf.InverseLerp(slideMinTime, slideMaxTime, slideTimer);
        getUpTime = Mathf.Lerp(quickGetUpTime, slowGetUpTime, used);
        getUpAcceleration = Mathf.Lerp(accelerate, slowGetUpAcceleration, used);
        getUpUntil = Time.time + getUpTime;
    }

    void UpdateThrow()
    {
        if (carried == null)
        {
            throwHeldAt = -1f;
            return;
        }

        if (Input.GetMouseButtonDown(1)) throwHeldAt = Time.time;
        if (throwHeldAt < 0f || !Input.GetMouseButtonUp(1)) return;

        // A quick click tosses it. A full wind-up launches it.
        float charge = Mathf.Clamp01((Time.time - throwHeldAt) / fullThrowTime);
        float speed = Mathf.Lerp(minThrowSpeed, maxThrowSpeed, charge);
        Vector3 direction = (playerCamera.transform.forward + Vector3.up * 0.25f).normalized;

        carried.ThrowRpc(direction * speed);
        carried = null;
        throwHeldAt = -1f;
    }

    public void DropCarried()
    {
        if (carried != null) carried.DropRpc();
        carried = null;
        throwHeldAt = -1f;
    }

    void ToggleCarry()
    {
        if (carried != null)
        {
            DropCarried();
            return;
        }

        CarryBox box = FindCarryable();
        if (box == null) return;

        // The host decides whether this works. If someone else already has
        // the box, the request is ignored and the next E press clears it.
        box.PickUpRpc();
        carried = box;
    }

    CarryBox FindCarryable()
    {
        // Reach past zombies and players, so a crowd can't block a pickup.
        const int mask = ~((1 << GameLayers.Player) | (1 << GameLayers.Zombie) | (1 << 2));
        Transform cam = playerCamera.transform;
        float distance = reach;

        if (Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, reach, mask, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.TryGetComponent(out CarryBox box)) return box;
            distance = hit.distance;
        }

        // Aiming close to a body is good enough.
        if (Physics.SphereCast(cam.position, 0.4f, cam.forward, out hit, distance,
                1 << GameLayers.Body, QueryTriggerInteraction.Ignore))
            return hit.collider.GetComponent<CarryBox>();

        return null;
    }

    static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}

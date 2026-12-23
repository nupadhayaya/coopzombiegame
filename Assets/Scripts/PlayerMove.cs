using Unity.Netcode;
using UnityEngine;

// Goes on the Player prefab. Needs a CharacterController, a NetworkObject,
// and a NetworkTransform whose authority is set to the owning client.
[RequireComponent(typeof(CharacterController))]
public class PlayerMove : NetworkBehaviour
{
    [Header("Movement (design doc 4.5)")]
    [SerializeField] float runSpeed = 6f;
    [SerializeField] float jumpHeight = 1.1f;
    [SerializeField] float gravity = -20f;
    [SerializeField] float carrySpeed = 4f;
    [SerializeField] float runAcceleration = 60f;
    [SerializeField] float airAcceleration = 12f;   // low, so jumps keep their speed

    [Header("Slide (tap C for a dash, hold C to keep sliding)")]
    [SerializeField] float slidePeakSpeed = 8.5f;
    [SerializeField] float slideAcceleration = 20f; // how hard the slide kicks off
    [SerializeField] float slideStartFriction = 1.5f;
    [SerializeField] float slideEndFriction = 7f;   // friction builds up to this
    [SerializeField] float slideEndSpeed = 3f;      // slower than this, you stand up
    [SerializeField] float slideMinTime = 0.15f;    // shortest slide, from a quick tap
    [SerializeField] float slideMaxTime = 1.5f;     // longest slide, however long you hold
    [SerializeField] float slideCooldown = 0.35f;
    [SerializeField] float slideSteering = 60f;     // degrees per second

    [Header("Getting up (quick after a tap, slow after a full slide)")]
    [SerializeField] float quickGetUpTime = 0.08f;
    [SerializeField] float slowGetUpTime = 0.35f;
    [SerializeField] float slowGetUpAcceleration = 12f;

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

    CharacterController controller;
    CarryBox carried;
    float pitch;
    float verticalSpeed;
    Vector3 planarVelocity;     // movement along the ground
    float airTime;

    const float CameraDrop = 0.7f;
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
    float standingCameraHeight;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        standingCameraHeight = playerCamera.transform.localPosition.y;
    }

    public override void OnNetworkSpawn()
    {
        // Off while we move the player, and it stays off on other people's copies.
        controller.enabled = false;
        playerCamera.enabled = IsOwner;

        if (!IsOwner) return;

        GoToStart();
        SetCursorLocked(true);
    }

    public void GoToStart()
    {
        if (sliding) EndSlide();
        planarVelocity = Vector3.zero;
        verticalSpeed = 0f;

        // The controller has to be off while we move the player. Players are
        // spread out so they don't appear inside each other.
        controller.enabled = false;
        transform.position = new Vector3(OwnerClientId * 2f, 1.1f, 0f);
        controller.enabled = true;
    }

    public override void OnNetworkDespawn()
    {
        if (IsOwner) SetCursorLocked(false);
    }

    void Update()
    {
        if (!IsSpawned || !IsOwner) return;

        if (Input.GetKeyDown(KeyCode.Escape)) SetCursorLocked(false);
        if (Input.GetMouseButtonDown(0)) SetCursorLocked(true);

        if (Cursor.lockState == CursorLockMode.Locked) Look();
        Move();
        if (Input.GetKeyDown(KeyCode.E)) ToggleCarry();
                UpdateThrow();
    }

    void Look()
    {
        transform.Rotate(0f, Input.GetAxis("Mouse X") * mouseSensitivity, 0f);
        pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * mouseSensitivity, -85f, 85f);
        playerCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    void Move()
    {
        Vector3 input = transform.right * Input.GetAxisRaw("Horizontal")
                      + transform.forward * Input.GetAxisRaw("Vertical");
        input = Vector3.ClampMagnitude(input, 1f);

        airTime = controller.isGrounded ? 0f : airTime + Time.deltaTime;
        bool grounded = airTime < GroundGrace;

        // Remember the press briefly, and while C is held in the air, so a slide
        // starts the moment you land.
        if (Input.GetKeyDown(KeyCode.C) || (!grounded && Input.GetKey(KeyCode.C)))
            slidePressedAt = Time.time;

        if (!sliding && CanStartSlide(input, grounded)) StartSlide(input);

        if (sliding)
        {
            Slide(input, grounded);
        }
        else
        {
            float topSpeed = carried != null ? carrySpeed : runSpeed;
            float acceleration = !grounded ? airAcceleration
                               : Time.time < getUpUntil ? getUpAcceleration
                               : runAcceleration;
            planarVelocity = Vector3.MoveTowards(planarVelocity, input * topSpeed, acceleration * Time.deltaTime);
        }

        if (controller.isGrounded && verticalSpeed < 0f) verticalSpeed = -2f; // stay on the floor

        if (grounded && Input.GetKeyDown(KeyCode.Space))
        {
            if (sliding) EndSlide(); // jumping out of a slide keeps its speed
            verticalSpeed = Mathf.Sqrt(jumpHeight * -2f * gravity);
            airTime = GroundGrace;
        }

        verticalSpeed += gravity * Time.deltaTime;
        controller.Move((planarVelocity + Vector3.up * verticalSpeed) * Time.deltaTime);
        MoveCamera();
    }

    bool CanStartSlide(Vector3 input, bool grounded)
    {
        return grounded
            && carried == null
            && input.sqrMagnitude > 0.01f
            && Time.time - slidePressedAt < InputMemory
            && Time.time >= slideReadyAt;
    }

    void StartSlide(Vector3 input)
    {
        sliding = true;
        slideKicking = true;
        slideTimer = 0f;
        slidePressedAt = -10f;

        // Carry over your current speed, pointed where you're moving.
        planarVelocity = input.normalized * Mathf.Max(planarVelocity.magnitude, slideEndSpeed);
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
        getUpAcceleration = Mathf.Lerp(runAcceleration, slowGetUpAcceleration, used);
        getUpUntil = Time.time + getUpTime;
    }

    void MoveCamera()
    {
        Vector3 position = playerCamera.transform.localPosition;
        float target = sliding ? standingCameraHeight - CameraDrop : standingCameraHeight;
        float time = sliding || getUpTime <= 0f ? quickGetUpTime : getUpTime;
        position.y = Mathf.MoveTowards(position.y, target, CameraDrop / Mathf.Max(time, 0.01f) * Time.deltaTime);
        playerCamera.transform.localPosition = position;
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
    void ToggleCarry()
    {
        if (carried != null)
        {
            carried.DropRpc();
            carried = null;
            return;
        }

        Transform cam = playerCamera.transform;
        if (Physics.Raycast(cam.position, cam.forward, out RaycastHit hit, reach)
            && hit.collider.TryGetComponent(out CarryBox box))
        {
            // The host decides whether this works. If someone else already has
            // the box, the request is ignored and the next E press clears it.
            box.PickUpRpc();
            carried = box;
        }
    }

    static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
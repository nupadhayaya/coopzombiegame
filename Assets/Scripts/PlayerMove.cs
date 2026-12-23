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

    [Header("Look")]
    [SerializeField] Camera playerCamera;   // child camera, disabled in the prefab
    [SerializeField] float mouseSensitivity = 2f;

    [Header("Carrying")]
    [SerializeField] float reach = 3f;

    CharacterController controller;
    CarryBox carried;
    float pitch;
    float verticalSpeed;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
    }

    public override void OnNetworkSpawn()
    {
        // Off while we move the player, and it stays off on other people's copies.
        controller.enabled = false;
        playerCamera.enabled = IsOwner;

        if (!IsOwner) return;

        // Spread players out so they don't spawn inside each other.
        transform.position = new Vector3(OwnerClientId * 2f, 1.1f, 0f);
        controller.enabled = true;
        SetCursorLocked(true);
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
        Vector3 velocity = Vector3.ClampMagnitude(input, 1f) * runSpeed;

        if (controller.isGrounded)
        {
            verticalSpeed = -2f; // keeps the player pressed to the floor
            if (Input.GetKeyDown(KeyCode.Space))
                verticalSpeed = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }

        verticalSpeed += gravity * Time.deltaTime;
        velocity.y = verticalSpeed;
        controller.Move(velocity * Time.deltaTime);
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

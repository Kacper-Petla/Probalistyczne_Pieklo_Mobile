using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(LineRenderer))]
public class RaycastPointer : NetworkBehaviour
{
    [SerializeField] private float maxDistance = 20.0f;
    [SerializeField] private LayerMask interactableLayer = ~0;
    [SerializeField] private Transform rayOrigin;
    [SerializeField] private Transform playerRig; // przypisz tutaj obiekt PlayerRig (rodzica kamery)

    [Header("Aiming")]
    [SerializeField] private float mouseSensitivity = 0.1f;
    [SerializeField] private float stickAimSpeed = 120.0f;
    [SerializeField] private float stickDeadzone = 0.12f;
    [SerializeField] private float maxPitchAngle = 75.0f;

    [Header("Grabbing & Turning")]
    [SerializeField] private float scrollSpeed = 3.0f;
    [SerializeField] private float minGrabDistance = 0.5f;
    [SerializeField] private float maxGrabDistance = 15.0f;
    [SerializeField] private float snapTurnAngle = 90.0f;

    private LineRenderer lineRenderer;
    private GrabbableObject grabbedObject = null;
    private float currentHoldDistance;
    private float aimPitch = 0f;
    private float aimYaw = 0f;

    public Transform RayOrigin => rayOrigin;
    public bool IsHoldingObject => grabbedObject != null;

    private InteractableHighlight currentHoveredTarget;

    private readonly NetworkVariable<Vector3> networkHitPoint = new(
        writePerm: NetworkVariableWritePermission.Server,
        readPerm: NetworkVariableReadPermission.Everyone
    );

    private readonly NetworkVariable<bool> networkHasHit = new(
        writePerm: NetworkVariableWritePermission.Server,
        readPerm: NetworkVariableReadPermission.Everyone
    );

    private void Awake()
    {
        lineRenderer = GetComponent<LineRenderer>();
        lineRenderer.positionCount = 2;
        if (rayOrigin == null) rayOrigin = transform;

        Vector3 startAngles = transform.localEulerAngles;
        aimPitch = NormalizeAngle(startAngles.x);
        aimYaw = NormalizeAngle(startAngles.y);
    }

    public override void OnNetworkSpawn()
    {
        networkHitPoint.OnValueChanged += OnHitPointChanged;
    }

    public override void OnNetworkDespawn()
    {
        networkHitPoint.OnValueChanged -= OnHitPointChanged;
    }

    private void Update()
    {
        if (IsServer)
        {
            UpdateAimWithMouse();
            UpdateAimWithGamepad();
            HandleSnapTurnInput();
            HandleGrabInput();
            PerformRaycast();
            HandleHoverHighlight();
            HandleDistanceAdjustment();
            HandleToolToggleInput();

            if (grabbedObject != null && !grabbedObject.IsGrabbed)
            {
                grabbedObject = null;
            }
        }

        UpdateVisualLine();
    }

    private void UpdateAimWithGamepad()
    {
        Gamepad gamepad = Gamepad.current;
        if (gamepad == null) return;

        // Przycisk Options (Start) - szybkie wycentrowanie wskaünika
        if (gamepad.startButton.wasPressedThisFrame)
        {
            aimPitch = 0f;
            aimYaw = 0f;
            transform.localRotation = Quaternion.identity;
            return;
        }

        Vector2 rightStick = gamepad.rightStick.ReadValue();
        if (rightStick.sqrMagnitude < stickDeadzone * stickDeadzone) return;

        aimYaw += rightStick.x * stickAimSpeed * Time.deltaTime;
        aimPitch -= rightStick.y * stickAimSpeed * Time.deltaTime;
        aimPitch = Mathf.Clamp(aimPitch, -maxPitchAngle, maxPitchAngle);

        transform.localRotation = Quaternion.Euler(aimPitch, aimYaw, 0f);
    }

    private void UpdateAimWithMouse()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        Vector2 delta = mouse.delta.ReadValue() * mouseSensitivity;
        if (delta.sqrMagnitude <= 0.0001f) return;

        aimYaw += delta.x;
        aimPitch -= delta.y;
        aimPitch = Mathf.Clamp(aimPitch, -maxPitchAngle, maxPitchAngle);

        transform.localRotation = Quaternion.Euler(aimPitch, aimYaw, 0f);
    }

    private void HandleSnapTurnInput()
    {
        Gamepad gamepad = Gamepad.current;
        if (gamepad == null) return;

        // L1 - obrÛt o -90 stopni
        if (gamepad.leftShoulder.wasPressedThisFrame)
        {
            RotateViewer(-snapTurnAngle);
        }

        // R1 (rightShoulder) lub South (buttonSouth na pilocie VR) - obrÛt o +90 stopni
        if (gamepad.rightShoulder.wasPressedThisFrame || gamepad.buttonSouth.wasPressedThisFrame)
        {
            RotateViewer(snapTurnAngle);
        }
    }

    private void RotateViewer(float yawDelta)
    {
        if (playerRig == null) return;

        if (TutorialManager.Instance != null)
        {
            TutorialManager.Instance.OnRotatedByPlayer();
        }

        playerRig.Rotate(Vector3.up, yawDelta, Space.World);
    }

    private void HandleToolToggleInput()
    {
        if (GameManager.Instance == null) return;

        Keyboard keyboard = Keyboard.current;
        Gamepad gamepad = Gamepad.current;

        // Klawisz N lub KÛ≥ko / East (buttonEast) - prze≥πczenie notatnika
        bool toggleNotebook = (keyboard != null && keyboard.nKey.wasPressedThisFrame) ||
                              (gamepad != null && gamepad.buttonEast.wasPressedThisFrame);
        if (toggleNotebook)
        {
            GameManager.Instance.ToggleNotebookSocket();

            if (TutorialManager.Instance != null)
            {
                TutorialManager.Instance.OnNotebookOpenedByPlayer();
            }
        }

        // Klawisz C lub Kwadrat / West (buttonWest) - prze≥πczenie kalkulatora
        bool toggleCalculator = (keyboard != null && keyboard.cKey.wasPressedThisFrame) ||
                                (gamepad != null && gamepad.buttonWest.wasPressedThisFrame);
        if (toggleCalculator)
        {
            GameManager.Instance.ToggleCalculatorSocket();
        }

        if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
        {
            if (TutorialManager.Instance != null)
            {
                TutorialManager.Instance.OnRotatedByPlayer();
            }
        }

        // Klawisz P - przejúcie do nastÍpnego pokoju (debug / test)
        bool nextRoom = keyboard != null && keyboard.pKey.wasPressedThisFrame;
        if (nextRoom)
        {
            GameManager.Instance.GoToNextRoom();
        }
    }

    private void HandleGrabInput()
    {
        Mouse mouse = Mouse.current;
        Gamepad gamepad = Gamepad.current;

        // Lewy przycisk myszy, R2 (rightTrigger) na DualSense lub North (buttonNorth na pilocie VR)
        bool grabPressed = (mouse != null && mouse.leftButton.wasPressedThisFrame) ||
                           (gamepad != null && gamepad.rightTrigger.wasPressedThisFrame) ||
                           (gamepad != null && gamepad.buttonNorth.wasPressedThisFrame);

        if (grabPressed)
        {
            if (grabbedObject != null && (!grabbedObject.IsGrabbed || grabbedObject == null))
            {
                grabbedObject = null;
            }

            if (grabbedObject != null)
            {
                grabbedObject.Drop();
                grabbedObject = null;
                return;
            }

            Ray ray = new Ray(rayOrigin.position, rayOrigin.forward);
            if (Physics.Raycast(ray, out RaycastHit hit, maxDistance, interactableLayer))
            {
                if (hit.collider.TryGetComponent<GrabbableObject>(out var targetObject))
                {
                    grabbedObject = targetObject;
                    currentHoldDistance = hit.distance;
                    grabbedObject.Grab(rayOrigin, hit.distance);
                }
                else if (hit.collider.TryGetComponent<IInteractable>(out var interactable))
                {
                    interactable.Interact(this, hit);
                }
            }
        }
    }

    private void HandleDistanceAdjustment()
    {
        if (grabbedObject == null) return;

        float verticalInput = 0f;

        if (Keyboard.current != null)
        {
            if (Keyboard.current.upArrowKey.isPressed) verticalInput += 1f;
            if (Keyboard.current.downArrowKey.isPressed) verticalInput -= 1f;
        }

        // Lewa ga≥ka pionowo na DualSense
        Gamepad gamepad = Gamepad.current;
        if (gamepad != null)
        {
            float stickY = gamepad.leftStick.ReadValue().y;
            if (Mathf.Abs(stickY) > stickDeadzone)
            {
                verticalInput += stickY;
            }
        }

        if (Mathf.Abs(verticalInput) > 0.01f)
        {
            currentHoldDistance += verticalInput * scrollSpeed * Time.deltaTime;
            currentHoldDistance = Mathf.Clamp(currentHoldDistance, minGrabDistance, maxGrabDistance);

            grabbedObject.UpdateHoldDistance(currentHoldDistance);
        }
    }

    private void HandleHoverHighlight()
    {
        Ray ray = new Ray(rayOrigin.position, rayOrigin.forward);
        InteractableHighlight newHovered = null;

        if (grabbedObject == null)
        {
            if (Physics.Raycast(ray, out RaycastHit hit, maxDistance, interactableLayer))
            {
                newHovered = hit.collider.GetComponentInParent<InteractableHighlight>();
            }
        }

        if (newHovered != currentHoveredTarget)
        {
            if (currentHoveredTarget != null)
            {
                currentHoveredTarget.SetHighlight(false);
            }

            if (newHovered != null)
            {
                newHovered.SetHighlight(true);
            }

            currentHoveredTarget = newHovered;
        }
    }

    private void PerformRaycast()
    {
        Ray ray = new Ray(rayOrigin.position, rayOrigin.forward);
        if (Physics.Raycast(ray, out RaycastHit hit, maxDistance, interactableLayer))
        {
            networkHitPoint.Value = hit.point;
            networkHasHit.Value = true;
        }
        else
        {
            networkHitPoint.Value = rayOrigin.position + rayOrigin.forward * maxDistance;
            networkHasHit.Value = false;
        }
    }

    private void UpdateVisualLine()
    {
        lineRenderer.SetPosition(0, rayOrigin.position);
        lineRenderer.SetPosition(1, networkHitPoint.Value);
    }

    private void OnHitPointChanged(Vector3 previousValue, Vector3 newValue)
    {
        UpdateVisualLine();
    }

    public void ForceGrab(GrabbableObject obj, float distance)
    {
        if (obj == null) return;

        grabbedObject = obj;
        currentHoldDistance = distance;
        grabbedObject.Grab(rayOrigin, currentHoldDistance);
    }

    private float NormalizeAngle(float angle)
    {
        while (angle > 180f) angle -= 360f;
        while (angle < -180f) angle += 360f;
        return angle;
    }
}
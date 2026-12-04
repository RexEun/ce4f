using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.UI;
using UnityEngine.XR;
using GahyeonCon.Audio;
using GahyeonCon.Core;
using GahyeonCon.Interactables;

namespace GahyeonCon.Player
{
    /// <summary>
    /// Dual-mode first-person player rig supporting Meta Quest 2 (OpenXR/XR InputDevices)
    /// and Keyboard + Mouse fallback.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerRigController : MonoBehaviour
    {
        [Header("Movement")]
        [SerializeField] private float moveSpeed = 4.6f;
        [SerializeField] private float sprintMultiplier = 1.35f;
        [SerializeField] private float gravity = -18f;
        [SerializeField] private float mouseSensitivity = 0.14f;
        [SerializeField] private float vrTurnSpeed = 110f;
        [SerializeField] private bool vrSnapTurn = false;
        [SerializeField] private float vrSnapAngle = 45f;
        [SerializeField] private float vrHandPitchOffset = 58f;

        [Header("Interaction & Shooting")]
        [SerializeField] private float interactDistance = 3.2f;
        [SerializeField] private float shootDistance = 45f;
        [SerializeField] private float shootCooldown = 0.18f;
        [SerializeField] private LayerMask interactLayerMask = ~0;

        [Header("Rig References")]
        [SerializeField] private Transform cameraOffset;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private Transform leftHandAnchor;
        [SerializeField] private Transform rightHandAnchor;
        [SerializeField] private LineRenderer vrPointerLine;
        [SerializeField] private Transform blasterModel;

        public Camera PlayerCamera => playerCamera;
        public string CurrentPrompt { get; private set; }
        public bool HasInteractableTarget { get; private set; }

        private CharacterController _cc;
        private float _verticalVelocity;
        private float _pitch;
        private bool _controlEnabled;
        private bool _cursorLocked;
        private bool _wasVrTriggerPressed;
        private bool _wasVrPrimaryPressed;
        private bool _wasVrSnapTurned;
        private bool _isXrActive;
        private bool _vrLogged;
        private Vector3 _spawnWorldPos;
        private Vector3 _spawnWorldForward;
        private XROrigin _xrOrigin;
        private TrackedPoseDriver _hmdPoseDriver;
        private float _lastShotTime;
        private Vector3 _blasterBaseLocalPos;
        private Vector3 _leftHandBasePos;
        private Vector3 _rightHandBasePos;
        private Quaternion _leftHandBaseRot;
        private Quaternion _rightHandBaseRot;
        private Vector3 _camBaseLocalPos;
        private float _swingTimer;
        private Coroutine _tracerRoutine;

        private readonly List<UnityEngine.XR.InputDevice> _leftDevices = new List<UnityEngine.XR.InputDevice>();
        private readonly List<UnityEngine.XR.InputDevice> _rightDevices = new List<UnityEngine.XR.InputDevice>();
        private readonly List<XRNodeState> _nodeStates = new List<XRNodeState>();

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _xrOrigin = GetComponent<XROrigin>();
            _spawnWorldPos = transform.position;
            _spawnWorldForward = transform.forward;
            if (playerCamera == null)
            {
                playerCamera = GetComponentInChildren<Camera>();
            }
            EnsureHmdPoseDriver();
        }

        private void EnsureHmdPoseDriver()
        {
            if (playerCamera == null) return;
            _hmdPoseDriver = playerCamera.GetComponent<TrackedPoseDriver>();
            if (_hmdPoseDriver == null)
            {
                bool wasActive = playerCamera.gameObject.activeSelf;
                playerCamera.gameObject.SetActive(false);

                _hmdPoseDriver = playerCamera.gameObject.AddComponent<TrackedPoseDriver>();
                _hmdPoseDriver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
                _hmdPoseDriver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;

                var posAct = new InputAction("HMD_Position", InputActionType.Value);
                posAct.AddBinding("<XRHMD>/centerEyePosition");
                posAct.AddBinding("<XRHMD>/devicePosition");
                var rotAct = new InputAction("HMD_Rotation", InputActionType.Value);
                rotAct.AddBinding("<XRHMD>/centerEyeRotation");
                rotAct.AddBinding("<XRHMD>/deviceRotation");
                posAct.Enable();
                rotAct.Enable();
                _hmdPoseDriver.positionInput = new InputActionProperty(posAct);
                _hmdPoseDriver.rotationInput = new InputActionProperty(rotAct);

                playerCamera.gameObject.SetActive(wasActive);
            }
            _hmdPoseDriver.enabled = XRSettings.isDeviceActive;
        }

        private void Start()
        {
            _isXrActive = XRSettings.isDeviceActive;
            if (vrPointerLine != null)
            {
                vrPointerLine.enabled = _isXrActive;
            }
            CacheBaseHandPoses();
        }

        public void SetReferences(Transform offset, Camera cam, Transform rightHand, LineRenderer pointerLine, Transform blaster = null, Transform leftHand = null)
        {
            cameraOffset = offset;
            playerCamera = cam;
            leftHandAnchor = leftHand;
            rightHandAnchor = rightHand;
            vrPointerLine = pointerLine;
            blasterModel = blaster;
            CacheBaseHandPoses();
        }

        private void CacheBaseHandPoses()
        {
            if (blasterModel != null) _blasterBaseLocalPos = blasterModel.localPosition;
            if (leftHandAnchor != null)
            {
                _leftHandBasePos = leftHandAnchor.localPosition;
                _leftHandBaseRot = leftHandAnchor.localRotation;
            }
            if (rightHandAnchor != null)
            {
                _rightHandBasePos = rightHandAnchor.localPosition;
                _rightHandBaseRot = rightHandAnchor.localRotation;
            }
            if (playerCamera != null)
            {
                _camBaseLocalPos = playerCamera.transform.localPosition;
            }
        }

        public void SetControlEnabled(bool enabled)
        {
            _controlEnabled = enabled;
            if (!_isXrActive)
            {
                SetCursorLock(enabled);
            }
        }

        public void SetFirstPersonArmsVisible(bool visible)
        {
            if (leftHandAnchor != null) leftHandAnchor.gameObject.SetActive(visible);
            if (rightHandAnchor != null) rightHandAnchor.gameObject.SetActive(visible);
        }

        private void SetCursorLock(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void Update()
        {
            _isXrActive = XRSettings.isDeviceActive;
            UpdateVrTransforms();

            if (!_controlEnabled)
            {
                HandleNonGameplayUiClick();
                CurrentPrompt = string.Empty;
                HasInteractableTarget = false;
                return;
            }

            HandleDesktopCursorToggle();
            HandleLookAndTurn();
            HandleMovement();
            HandleInteractionAndShooting();
        }

        private void UpdateVrTransforms()
        {
            if (_hmdPoseDriver != null) _hmdPoseDriver.enabled = _isXrActive;

            if (!_isXrActive)
            {
                if (cameraOffset != null) cameraOffset.localPosition = new Vector3(0f, 1.6f, 0f);
                if (vrPointerLine != null) vrPointerLine.enabled = false;
                return;
            }

            RecenterCameraOffset();

            // Update Left & Right hand anchors
            InputTracking.GetNodeStates(_nodeStates);
            foreach (var node in _nodeStates)
            {
                if (node.nodeType == XRNode.LeftHand && leftHandAnchor != null)
                {
                    if (node.TryGetPosition(out Vector3 lPos))
                        leftHandAnchor.localPosition = lPos;
                    if (node.TryGetRotation(out Quaternion lRot))
                        leftHandAnchor.localRotation = lRot * Quaternion.Euler(vrHandPitchOffset, 0f, 0f);
                }
                else if (node.nodeType == XRNode.RightHand && rightHandAnchor != null)
                {
                    if (node.TryGetPosition(out Vector3 handPos))
                        rightHandAnchor.localPosition = handPos;
                    if (node.TryGetRotation(out Quaternion handRot))
                        rightHandAnchor.localRotation = handRot * Quaternion.Euler(vrHandPitchOffset, 0f, 0f);
                }
            }

            if (vrPointerLine != null && rightHandAnchor != null)
            {
                vrPointerLine.enabled = true;
                Vector3 origin = rightHandAnchor.position;
                Vector3 dir = rightHandAnchor.forward;
                float dist = 6f;
                if (Physics.Raycast(origin, dir, out RaycastHit ptrHit, 6f, interactLayerMask, QueryTriggerInteraction.Collide))
                {
                    dist = ptrHit.distance;
                }
                vrPointerLine.SetPosition(0, origin);
                vrPointerLine.SetPosition(1, origin + dir * dist);
            }
        }

        private void LateUpdate()
        {
            if (_isXrActive)
            {
                RecenterCameraOffset();
            }
        }

        private void RecenterCameraOffset()
        {
            if (playerCamera == null) return;

            // Keep VR eye height natural (Floor mode already includes real height, so CameraOffset.y = 0)
            if (cameraOffset != null)
            {
                float headLocalY = playerCamera.transform.localPosition.y;
                float targetOffsetY = (headLocalY > 0.5f) ? 0f : 1.35f;
                cameraOffset.localPosition = new Vector3(0f, targetOffsetY, 0f);
            }

            bool inElevatorWait = GameManager.Instance == null
                || GameManager.Instance.CurrentState == GameState.Title
                || GameManager.Instance.CurrentState == GameState.ElevatorRiding;

            if (inElevatorWait && _xrOrigin != null)
            {
                // Keep player's HMD horizontally centered inside the elevator without changing Rig Y
                Vector3 desiredEyePos = new Vector3(_spawnWorldPos.x, playerCamera.transform.position.y, _spawnWorldPos.z);
                _xrOrigin.MoveCameraToWorldLocation(desiredEyePos);
                transform.position = new Vector3(transform.position.x, _spawnWorldPos.y, transform.position.z);

                if (!_vrLogged)
                {
                    _xrOrigin.MatchOriginUpCameraForward(Vector3.up, _spawnWorldForward);
                    _vrLogged = true;
                    Debug.Log($"[VR Ready] Device={XRSettings.loadedDeviceName}, Rig={transform.position}, Cam={playerCamera.transform.position}");
                }
            }
        }

        private void HandleDesktopCursorToggle()
        {
            if (_isXrActive || Keyboard.current == null || Mouse.current == null) return;

            if (Keyboard.current.escapeKey.wasPressedThisFrame || Keyboard.current.tabKey.wasPressedThisFrame)
            {
                SetCursorLock(!_cursorLocked);
            }
            else if (!_cursorLocked && Mouse.current.leftButton.wasPressedThisFrame)
            {
                SetCursorLock(true);
            }
        }

        private void HandleLookAndTurn()
        {
            // Desktop mouse look
            if (!_isXrActive && _cursorLocked && Mouse.current != null && playerCamera != null)
            {
                Vector2 delta = Mouse.current.delta.ReadValue();
                transform.Rotate(Vector3.up, delta.x * mouseSensitivity);
                _pitch = Mathf.Clamp(_pitch - delta.y * mouseSensitivity, -80f, 80f);
                playerCamera.transform.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
            }

            // VR Right Thumbstick (Snap Turn or Smooth Turn)
            if (TryGetRightStick(out Vector2 rightStick))
            {
                if (vrSnapTurn)
                {
                    if (!_wasVrSnapTurned && Mathf.Abs(rightStick.x) > 0.65f)
                    {
                        transform.Rotate(Vector3.up, Mathf.Sign(rightStick.x) * vrSnapAngle);
                        _wasVrSnapTurned = true;
                    }
                    else if (Mathf.Abs(rightStick.x) < 0.25f)
                    {
                        _wasVrSnapTurned = false;
                    }
                }
                else if (Mathf.Abs(rightStick.x) > 0.2f)
                {
                    transform.Rotate(Vector3.up, rightStick.x * vrTurnSpeed * Time.deltaTime);
                }
            }
        }

        private void HandleMovement()
        {
            Vector2 moveInput = Vector2.zero;
            bool sprinting = false;

            bool canSprint = GameManager.Instance == null || !GameManager.Instance.IsSprintSealed;
            if (Keyboard.current != null)
            {
                if (Keyboard.current.wKey.isPressed) moveInput.y += 1f;
                if (Keyboard.current.sKey.isPressed) moveInput.y -= 1f;
                if (Keyboard.current.dKey.isPressed) moveInput.x += 1f;
                if (Keyboard.current.aKey.isPressed) moveInput.x -= 1f;
                sprinting = canSprint && Keyboard.current.leftShiftKey.isPressed;
            }

            if (TryGetLeftStick(out Vector2 vrStick) && vrStick.sqrMagnitude > 0.04f)
            {
                moveInput = vrStick;
            }
            if (canSprint && IsVrSprintPressed())
            {
                sprinting = true;
            }

            if (moveInput.sqrMagnitude > 1f) moveInput.Normalize();

            Transform basis = (playerCamera != null) ? playerCamera.transform : transform;
            Vector3 forward = basis.forward;
            forward.y = 0f;
            forward.Normalize();
            Vector3 right = basis.right;
            right.y = 0f;
            right.Normalize();

            float speed = moveSpeed * (sprinting ? sprintMultiplier : 1f);
            Vector3 horizontal = (forward * moveInput.y + right * moveInput.x) * speed;

            if (_cc.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f;
            }
            _verticalVelocity += gravity * Time.deltaTime;

            Vector3 velocity = horizontal + Vector3.up * _verticalVelocity;
            _cc.Move(velocity * Time.deltaTime);

            UpdateDesktopArmSwing(horizontal.magnitude, sprinting);
        }

        private void UpdateDesktopArmSwing(float horizSpeed, bool sprinting)
        {
            if (_isXrActive) return;

            bool isMoving = horizSpeed > 0.25f && _cc.isGrounded;
            if (isMoving)
            {
                float freq = sprinting ? 13.5f : 8.5f;
                _swingTimer += Time.deltaTime * freq;

                float sin = Mathf.Sin(_swingTimer);
                float cos = Mathf.Cos(_swingTimer * 2f);

                float posAmpZ = sprinting ? 0.095f : 0.045f;
                float posAmpY = sprinting ? 0.035f : 0.015f;
                float rotAmpX = sprinting ? 26f : 11f;

                if (leftHandAnchor != null)
                {
                    Vector3 targetPos = _leftHandBasePos + new Vector3(0f, Mathf.Abs(sin) * posAmpY, sin * posAmpZ);
                    Quaternion targetRot = _leftHandBaseRot * Quaternion.Euler(-sin * rotAmpX - (sprinting ? 10f : 0f), 0f, 0f);
                    leftHandAnchor.localPosition = Vector3.Lerp(leftHandAnchor.localPosition, targetPos, Time.deltaTime * 16f);
                    leftHandAnchor.localRotation = Quaternion.Slerp(leftHandAnchor.localRotation, targetRot, Time.deltaTime * 16f);
                }

                if (rightHandAnchor != null)
                {
                    Vector3 targetPos = _rightHandBasePos + new Vector3(0f, Mathf.Abs(sin) * posAmpY, -sin * posAmpZ);
                    Quaternion targetRot = _rightHandBaseRot * Quaternion.Euler(sin * rotAmpX - (sprinting ? 8f : 0f), 0f, 0f);
                    rightHandAnchor.localPosition = Vector3.Lerp(rightHandAnchor.localPosition, targetPos, Time.deltaTime * 16f);
                    rightHandAnchor.localRotation = Quaternion.Slerp(rightHandAnchor.localRotation, targetRot, Time.deltaTime * 16f);
                }

                if (playerCamera != null)
                {
                    float bobY = cos * (sprinting ? 0.032f : 0.014f);
                    playerCamera.transform.localPosition = Vector3.Lerp(playerCamera.transform.localPosition, _camBaseLocalPos + Vector3.up * bobY, Time.deltaTime * 14f);
                }
            }
            else
            {
                _swingTimer = 0f;
                if (leftHandAnchor != null)
                {
                    leftHandAnchor.localPosition = Vector3.Lerp(leftHandAnchor.localPosition, _leftHandBasePos, Time.deltaTime * 10f);
                    leftHandAnchor.localRotation = Quaternion.Slerp(leftHandAnchor.localRotation, _leftHandBaseRot, Time.deltaTime * 10f);
                }
                if (rightHandAnchor != null)
                {
                    rightHandAnchor.localPosition = Vector3.Lerp(rightHandAnchor.localPosition, _rightHandBasePos, Time.deltaTime * 10f);
                    rightHandAnchor.localRotation = Quaternion.Slerp(rightHandAnchor.localRotation, _rightHandBaseRot, Time.deltaTime * 10f);
                }
                if (playerCamera != null)
                {
                    playerCamera.transform.localPosition = Vector3.Lerp(playerCamera.transform.localPosition, _camBaseLocalPos, Time.deltaTime * 10f);
                }
            }
        }

        private void HandleInteractionAndShooting()
        {
            Ray ray = GetInteractionRay();
            IInteractable target = null;

            if (Physics.Raycast(ray, out RaycastHit hit, interactDistance, interactLayerMask, QueryTriggerInteraction.Collide))
            {
                target = hit.collider.GetComponentInParent<IInteractable>();
            }

            if (target != null)
            {
                HasInteractableTarget = true;
                CurrentPrompt = target.GetPromptText();
            }
            else
            {
                HasInteractableTarget = false;
                CurrentPrompt = string.Empty;
            }

            bool ePressed = Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
            bool leftClick = !_isXrActive && _cursorLocked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            bool vrTrigger = WasVrTriggerPressedThisFrame();
            bool vrPrimary = WasVrPrimaryPressedThisFrame();

            // Interact if E/Primary pressed, or if clicking directly on a close interactable
            if (target != null && (ePressed || vrPrimary || ((leftClick || vrTrigger) && target.CanInteract())))
            {
                if (target.CanInteract())
                {
                    target.Interact();
                }
                return;
            }

            // Otherwise, Left Click or VR Trigger fires the blaster
            if (leftClick || vrTrigger)
            {
                FireShot(ray);
            }
        }

        private void FireShot(Ray ray)
        {
            if (Time.time - _lastShotTime < shootCooldown) return;
            _lastShotTime = Time.time;

            if (GameManager.Instance != null)
            {
                GameManager.Instance.PlaySfx(ProceduralAudioLibrary.BlasterShoot, 0.7f, Random.Range(0.95f, 1.08f));
            }

            Vector3 startPos = (blasterModel != null) ? blasterModel.position + blasterModel.forward * 0.2f : ray.origin;
            Vector3 endPos = ray.origin + ray.direction * shootDistance;

            if (Physics.Raycast(ray, out RaycastHit hit, shootDistance, interactLayerMask, QueryTriggerInteraction.Ignore))
            {
                endPos = hit.point;
                IShootable shootable = hit.collider.GetComponentInParent<IShootable>();
                if (shootable != null)
                {
                    shootable.OnShot(hit.point, hit.normal);
                }
            }

            if (_tracerRoutine != null) StopCoroutine(_tracerRoutine);
            _tracerRoutine = StartCoroutine(ShowShotTracerAndRecoil(startPos, endPos));
        }

        private IEnumerator ShowShotTracerAndRecoil(Vector3 start, Vector3 end)
        {
            if (blasterModel != null)
            {
                blasterModel.localPosition = _blasterBaseLocalPos - Vector3.forward * 0.06f;
            }

            if (vrPointerLine != null && !_isXrActive)
            {
                vrPointerLine.enabled = true;
                vrPointerLine.SetPosition(0, start);
                vrPointerLine.SetPosition(1, end);
            }

            yield return new WaitForSeconds(0.06f);

            if (blasterModel != null)
            {
                blasterModel.localPosition = _blasterBaseLocalPos;
            }

            if (vrPointerLine != null && !_isXrActive)
            {
                vrPointerLine.enabled = false;
            }
        }

        private void HandleNonGameplayUiClick()
        {
            // Allows VR Trigger/A button or Enter/Space to click world-space UI buttons in Title / Result states
            bool vrTrigger = WasVrTriggerPressedThisFrame();
            bool vrPrimary = WasVrPrimaryPressedThisFrame();
            bool enterClick = Keyboard.current != null && (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame);

            if (!vrTrigger && !vrPrimary && !enterClick) return;

            Ray ray = GetInteractionRay();
            if (Physics.Raycast(ray, out RaycastHit hit, 15f))
            {
                Button btn = hit.collider.GetComponentInParent<Button>();
                if (btn != null && btn.interactable)
                {
                    btn.onClick.Invoke();
                    return;
                }
            }

            // Fallback in Victory/GameOver so VR players can restart easily with A/X or Trigger
            if ((vrPrimary || vrTrigger) && GameManager.Instance != null &&
                (GameManager.Instance.CurrentState == GameState.Victory || GameManager.Instance.CurrentState == GameState.GameOver))
            {
                GameManager.Instance.RestartGame();
            }
        }

        private Ray GetInteractionRay()
        {
            if (_isXrActive && rightHandAnchor != null)
            {
                return new Ray(rightHandAnchor.position, rightHandAnchor.forward);
            }
            if (playerCamera != null)
            {
                return new Ray(playerCamera.transform.position, playerCamera.transform.forward);
            }
            return new Ray(transform.position + Vector3.up * 1.6f, transform.forward);
        }

        private bool WasVrInteractPressedThisFrame()
        {
            return WasVrTriggerPressedThisFrame() || WasVrPrimaryPressedThisFrame();
        }

        private bool WasVrTriggerPressedThisFrame()
        {
            InputDevices.GetDevicesAtXRNode(XRNode.RightHand, _rightDevices);
            bool triggerNow = false;
            foreach (var dev in _rightDevices)
            {
                if (dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out bool trig) && trig)
                    triggerNow = true;
            }
            bool justPressed = triggerNow && !_wasVrTriggerPressed;
            _wasVrTriggerPressed = triggerNow;
            return justPressed;
        }

        private bool WasVrPrimaryPressedThisFrame()
        {
            InputDevices.GetDevicesAtXRNode(XRNode.RightHand, _rightDevices);
            bool primaryNow = false;
            foreach (var dev in _rightDevices)
            {
                if (dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool prim) && prim)
                    primaryNow = true;
            }
            bool justPressed = primaryNow && !_wasVrPrimaryPressed;
            _wasVrPrimaryPressed = primaryNow;
            return justPressed;
        }

        private bool IsVrSprintPressed()
        {
            InputDevices.GetDevicesAtXRNode(XRNode.LeftHand, _leftDevices);
            foreach (var dev in _leftDevices)
            {
                if (dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out bool grip) && grip)
                    return true;
                if (dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxisClick, out bool stickClick) && stickClick)
                    return true;
            }
            return false;
        }

        private bool TryGetLeftStick(out Vector2 stick)
        {
            stick = Vector2.zero;
            InputDevices.GetDevicesAtXRNode(XRNode.LeftHand, _leftDevices);
            foreach (var dev in _leftDevices)
            {
                if (dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out stick))
                    return true;
            }
            return false;
        }

        private bool TryGetRightStick(out Vector2 stick)
        {
            stick = Vector2.zero;
            InputDevices.GetDevicesAtXRNode(XRNode.RightHand, _rightDevices);
            foreach (var dev in _rightDevices)
            {
                if (dev.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out stick))
                    return true;
            }
            return false;
        }
    }
}

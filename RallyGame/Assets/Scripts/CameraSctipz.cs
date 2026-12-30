using UnityEngine;
using UnityEngine.InputSystem;

// Rally chase and body-mounted driving views.
// Attach to the Main Camera (NOT as a child of the car) and drag the car into "Target".
[RequireComponent(typeof(Camera))]
public class FollowCamera : MonoBehaviour
{
    [SerializeField] private Transform target;

    [Header("Position")]
    [SerializeField] private float distance = 6f;
    [SerializeField] private float height = 2.5f;
    [SerializeField] private float lookHeight = 1f;

    [Tooltip("Forward sightline on rally stages, in metres at full speed.")]
    [SerializeField, Min(0f)] private float chaseLookAhead;
    [Tooltip("Speed where the chase lens reaches its widest angle. Zero uses the shared speed setting.")]
    [SerializeField, Min(0f)] private float chaseFullFovKmh;

    [SerializeField, Range(0.75f, 1f)] private float rigidChaseScale = 1f;

    [Header("Smoothing")]
    [Tooltip("Higher = camera sticks to its spot more tightly.")]
    [SerializeField] private float positionSmoothing = 10f;
    [Tooltip("Higher = camera swings behind the car faster. Lower = more drift view.")]
    [SerializeField] private float rotationSmoothing = 3f;

    [Header("Speed FOV (set boost to 0 to turn off)")]
    [SerializeField] private float baseFov = 60f;
    [SerializeField] private float fovBoost = 12f;
    [SerializeField] private float speedForMaxFov = 40f; // m/s (about 144 km/h)

    [Header("High-speed camera effects")]
    [SerializeField, Min(0f)] private float highSpeedPullback = 0.8f;
    [SerializeField, Range(0f, 1f)] private float vibrationDegrees = 0.24f;

    [Tooltip("Motion blur at the outer edges of the driving view.")]
    [SerializeField, Range(0f, 1f)] private float peripheralBlurStrength = 1f;

    [Header("Wind")]
    [SerializeField] private AudioClip windLoop;
    [SerializeField, Range(0f, 1f)] private float windVolume = 0.30f;
    private AudioSource windSource;

    [Header("Hood view")]
    [Tooltip("The positioned hood camera. Defaults to Camera (2), then the built-in hood position.")]
    [SerializeField] private Camera hoodCamera;
    [Tooltip("Cycle views with C or Gamepad Y/Triangle. Hold Shift+C to choose a different view at random.")]
    [SerializeField] private KeyCode switchViewKey = KeyCode.C;

    [Header("Roof view")]
    [Tooltip("Optional. Leave empty to use a camera named Roof or the built-in roof view.")]
    [SerializeField] private Camera roofCamera;

    [Header("Interior view")]
    [Tooltip("Optional. Leave empty to use the driver-eye settings below (or a camera named Interior if one exists).")]
    [SerializeField] private Camera interiorCamera;
    [Tooltip("Driver's eye position in car-local metres: x = left/right, y = up, z = forward.")]
    [SerializeField] private Vector3 interiorPosition = new Vector3(-0.34f, 0.916f, -0.043f);
    [Tooltip("Look direction in degrees: x = pitch (down is positive), y = turn.")]
    [SerializeField] private Vector3 interiorRotation = new Vector3(7.77f, 0f, 0f);
    [SerializeField, Range(40f, 100f)] private float interiorFov = 75f;

    [Header("Interior look-around (hold right mouse button)")]
    [Tooltip("How far you can turn your head left and right, in degrees.")]
    [SerializeField, Range(0f, 180f)] private float interiorMaxYaw = 90f;
    [Tooltip("How far you can look up and down, in degrees.")]
    [SerializeField, Range(0f, 90f)] private float interiorMaxPitch = 40f;
    [Tooltip("Degrees of head turn per mouse movement.")]
    [SerializeField, Min(0f)] private float lookSensitivity = 3f;
    [Tooltip("How fast the view eases back to centre after releasing the button.")]
    [SerializeField, Min(0f)] private float lookReturnSpeed = 8f;
    private float lookYaw;
    private float lookPitch;
    private bool lookingAround;
    private CursorLockMode cursorBeforeLook;

    [SerializeField, Range(0f, 1f)] private float speedStreakStrength = 0.85f;
    private RallySpeedStreaks streaks;
    private Rigidbody vehicleBody;
    private Camera cam;
    private G36Mirrors mirrors;
    private InputActionMap cameraActions;
    private InputAction cameraCycleAction;
    private enum View { Normal, Chase, Hood, Bumper, Roof, FarChase, Interior }
    private View currentView = View.Normal;
    private bool IsMounted => currentView == View.Hood || currentView == View.Bumper || currentView == View.Roof || currentView == View.Interior;
    private float chaseNearClip;
    private Transform chaseParent;
    private float currentYaw;
    private float normalPitch;
    private float chaseAnchorHeight;
    private Vector3 chaseOffset;
    private Vector3 sightline;
    private Vector3 lastTargetPosition;
    private float smoothedSpeed;
    private float previousSpeed;
    private float accelerationLoad;
    public float PeripheralBlur { get; private set; }

    [Header("Interior zoom (mouse wheel)")]
    [Tooltip("How much each scroll notch zooms. Higher = faster zoom.")]
    [SerializeField, Min(0f)] private float zoomSpeed = 0.15f;
    [Tooltip("Closest zoom. 2 = twice as close. Scrolling back out returns to the normal view.")]
    [SerializeField, Min(1f)] private float maxZoom = 2.5f;
    [Tooltip("How fast the zoom eases to its new level.")]
    [SerializeField, Min(0f)] private float zoomSmoothing = 10f;
    [Tooltip("On = you must hold the right mouse button to zoom, like the interior look-around. Off = the wheel zooms on its own.")]
    [SerializeField] private bool zoomNeedsRightClick = true;
    [Tooltip("On = the zoom pops back to normal when you let go of the right mouse button, like the interior look-around. Off = the zoom stays where you left it.")]
    [SerializeField] private bool zoomReturnsOnRelease = true;
    private float zoomTarget = 1f;
    private float zoom = 1f;

    private void Awake()
    {
        cam = GetComponent<Camera>();
        BindEnabledVehicle();

        if (target == null)
        {
            Debug.LogError("[FollowCamera] Drag your car into the Target slot.", this);
            enabled = false;
            return;
        }

        vehicleBody = target.GetComponentInParent<Rigidbody>();
        mirrors = target.GetComponentInChildren<G36Mirrors>();

        if (hoodCamera == null) hoodCamera = FindSceneCamera("Camera(2)");
        if (roofCamera == null) roofCamera = FindSceneCamera("Roof");
        if (interiorCamera == null) interiorCamera = FindSceneCamera("Interior");
        SetUpMountCamera(hoodCamera);
        SetUpMountCamera(roofCamera);
        SetUpMountCamera(interiorCamera);
    }

    private bool BindEnabledVehicle()
    {
        if (!target || target.gameObject.activeInHierarchy) return false;
        var selected = VehicleSceneBinding.Resolve(target.GetComponentInParent<WhellContoll>(true), gameObject.scene);
        if (!selected || !selected.isActiveAndEnabled) return false;
        if (mirrors) mirrors.Hide();
        target = selected.transform;
        vehicleBody = selected.GetComponent<Rigidbody>();
        mirrors = target.GetComponentInChildren<G36Mirrors>();
        SetUpMountCamera(hoodCamera);
        SetUpMountCamera(roofCamera);
        SetUpMountCamera(interiorCamera);
        return true;
    }

    private Camera FindSceneCamera(string nameWithoutSpaces)
    {
        foreach (Camera candidate in FindObjectsByType<Camera>(FindObjectsInactive.Include))
        {
            if (candidate != cam && candidate.gameObject.scene == gameObject.scene &&
                string.Equals(candidate.name.Replace(" ", ""), nameWithoutSpaces, System.StringComparison.OrdinalIgnoreCase))
                return candidate;
        }
        return null;
    }

    private void SetUpMountCamera(Camera mount)
    {
        if (mount == null || mount == cam) return;

        // Keep rendering through the gameplay camera so its HUD, display and effects follow every view.
        if (!mount.transform.IsChildOf(target))
            mount.transform.SetParent(target, true);
        mount.enabled = false;
        if (mount.TryGetComponent(out FollowCamera duplicateFollow) && duplicateFollow != this)
            duplicateFollow.enabled = false;
        if (mount.TryGetComponent(out AudioListener mountListener) && mountListener.isActiveAndEnabled)
        {
            foreach (AudioListener listener in FindObjectsByType<AudioListener>())
                if (listener != mountListener && listener.isActiveAndEnabled)
                {
                    mountListener.enabled = false;
                    break;
                }
        }
    }

    private void Start()
    {
        BindEnabledVehicle();
        SnapToTarget();
        if (windLoop != null)
        {
            windSource = gameObject.AddComponent<AudioSource>();
            windSource.playOnAwake = false;
            windSource.loop = true;
            windSource.clip = windLoop;
            windSource.spatialBlend = 0f;
            windSource.volume = 0f;
        }
        if (speedStreakStrength <= 0f) return;
        var overlay = new GameObject("Speed streaks", typeof(RectTransform), typeof(Canvas));
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(overlay, gameObject.scene);
        var canvas = overlay.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = short.MinValue;
        canvas.targetDisplay = cam.targetDisplay;
        var layer = new GameObject("Streak mesh", typeof(RectTransform), typeof(CanvasRenderer));
        layer.transform.SetParent(overlay.transform, false);
        streaks = layer.AddComponent<RallySpeedStreaks>();
        streaks.raycastTarget = false;
        streaks.rectTransform.anchorMin = Vector2.zero;
        streaks.rectTransform.anchorMax = Vector2.one;
        streaks.rectTransform.sizeDelta = Vector2.zero;
    }

    private void OnEnable()
    {
        if (cameraActions == null)
        {
            cameraActions = new InputActionMap("Camera");
            cameraCycleAction = cameraActions.AddAction("CycleView", InputActionType.Button);
            cameraCycleAction.AddBinding("<Gamepad>/buttonNorth");
        }

        cameraActions.Enable();
    }

    private void OnDestroy()
    {
        if (windSource != null) Destroy(windSource);
        if (streaks != null) Destroy(streaks.canvas.gameObject);
        if (cameraActions != null) cameraActions.Dispose();
    }

    private void OnDisable()
    {
        if (freeCamera == this) RestoreDrivingView();
        if (mirrors) mirrors.Hide();
        if (lookingAround)
        {
            lookingAround = false;
            Cursor.lockState = cursorBeforeLook;
        }
        if (cameraActions != null) cameraActions.Disable();
        if (windSource != null) windSource.Stop();
        if (streaks != null) streaks.Advance(0f, 0f);
    }

    public void SnapToTarget()
    {
        if (target == null) return;
        lastTargetPosition = target.position;
        smoothedSpeed = vehicleBody != null ? vehicleBody.linearVelocity.magnitude : 0f;
        previousSpeed = smoothedSpeed;
        accelerationLoad = 0f;
        PeripheralBlur = 0f;
        if (IsMounted)
        {
            ApplyMount();
            return;
        }

        if (currentView == View.Normal)
        {
            currentYaw = target.eulerAngles.y;
            PlaceNormal(1f);
            return;
        }

        float lens = ChaseLensFraction();
        cam.fieldOfView = baseFov + fovBoost * lens;
        if (currentView == View.Chase)
        {
            PlaceRigidChase();
            return;
        }

        currentYaw = target.eulerAngles.y;

        // Start right behind the car instead of flying in from wherever the camera was.
        chaseAnchorHeight = target.position.y;
        sightline = target.forward * (chaseLookAhead * Mathf.Lerp(0.25f, 1f, lens));
        chaseOffset = GetFarChaseOffset(highSpeedPullback * SpeedIntensity());
        Vector3 anchor = target.position - Vector3.up * (0.28f * lens);
        transform.position = anchor + chaseOffset;
        transform.LookAt(anchor + Vector3.up * lookHeight + sightline);
    }

    private static FollowCamera freeCamera;
    private readonly System.Collections.Generic.List<Canvas> hiddenHud = new();
    private float savedScale, savedNear, savedFov, savedBlur, freeYaw, freePitch;
    private bool savedAudioPause, savedCursorVisible;
    private CursorLockMode savedLock;
    private Vector3 savedPosition, freePosition;
    private Quaternion savedRotation;

    private void EnterFreeCamera()
    {
        freeCamera = this;
        savedScale = Time.timeScale;
        savedAudioPause = AudioListener.pause;
        savedLock = lookingAround ? cursorBeforeLook : Cursor.lockState;
        savedCursorVisible = Cursor.visible;
        lookingAround = false;
        savedPosition = transform.localPosition;
        savedRotation = transform.localRotation;
        savedNear = cam.nearClipPlane;
        savedFov = cam.fieldOfView;
        savedBlur = PeripheralBlur;
        freePosition = transform.position;
        freeYaw = transform.eulerAngles.y;
        freePitch = Mathf.Clamp(Mathf.DeltaAngle(0f, transform.eulerAngles.x), -89f, 89f);

        Time.timeScale = 0f;
        AudioListener.pause = true;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        cam.nearClipPlane = .035f;
        PeripheralBlur = 0f;
        if (mirrors) mirrors.Hide();
        foreach (var canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
        {
            if (!canvas.isRootCanvas || !canvas.enabled || canvas.renderMode == RenderMode.WorldSpace ||
                canvas.gameObject.scene != gameObject.scene) continue;
            hiddenHud.Add(canvas);
            canvas.enabled = false;
        }
    }

    public static void ExitFreeCamera()
    {
        if (freeCamera) freeCamera.RestoreDrivingView();
    }

    private void RestoreDrivingView()
    {
        freeCamera = null;
        Time.timeScale = savedScale;
        AudioListener.pause = savedAudioPause;
        Cursor.lockState = savedLock;
        Cursor.visible = savedCursorVisible;
        foreach (var canvas in hiddenHud)
            if (canvas) canvas.enabled = true;
        hiddenHud.Clear();
        transform.SetLocalPositionAndRotation(savedPosition, savedRotation);
        cam.nearClipPlane = savedNear;
        cam.fieldOfView = savedFov;
        PeripheralBlur = savedBlur;
    }

    private void Fly(Gamepad pad)
    {
        float dt = Mathf.Min(.05f, Time.unscaledDeltaTime);
        Vector2 look = (Mouse.current?.delta.ReadValue() ?? Vector2.zero) * .10f;
        if (pad != null) look += pad.rightStick.ReadValue() * (115f * dt);
        freeYaw += look.x;
        freePitch = Mathf.Clamp(freePitch - look.y, -89f, 89f);
        Vector2 move = pad?.leftStick.ReadValue() ?? Vector2.zero;
        float lift = pad == null ? 0f : pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
        move.x += (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0);
        move.y += (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0);
        lift += (Input.GetKey(KeyCode.E) ? 1 : 0) - (Input.GetKey(KeyCode.Q) ? 1 : 0);
        bool fast = Input.GetKey(KeyCode.LeftShift) || pad?.leftStickButton.isPressed == true;
        Quaternion aim = Quaternion.Euler(freePitch, freeYaw, 0f);
        Vector3 direction = aim * new Vector3(move.x, 0f, move.y) + Vector3.up * lift;
        freePosition += Vector3.ClampMagnitude(direction, 1f) * ((fast ? 12f : 5.5f) * dt);
        transform.SetPositionAndRotation(freePosition, aim);
    }

    private void Update()
    {
        var pad = Gamepad.current;
        bool toggle = Input.GetKeyDown(KeyCode.F) || pad?.rightStickButton.wasPressedThisFrame == true;
        if (freeCamera == this)
        {
            if (toggle || pad?.buttonEast.wasPressedThisFrame == true || Input.GetKeyDown(KeyCode.Escape))
                RestoreDrivingView();
            else Fly(pad);
            return;
        }
        if (toggle && !freeCamera && Time.timeScale > 0f && cam.isActiveAndEnabled)
        {
            EnterFreeCamera();
            return;
        }
        if (Time.timeScale == 0f) return;
        UpdateInteriorLook(Time.deltaTime);
        UpdateZoom(Time.deltaTime);
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (!shift)
        {
            for (int i = 0; i <= (int)View.Interior; i++)
            {
                if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i)) ||
                    Input.GetKeyDown((KeyCode)((int)KeyCode.Keypad1 + i)))
                {
                    SelectView((View)i);
                    return;
                }
            }
        }
        if (Input.GetKeyDown(switchViewKey) || cameraCycleAction.WasPressedThisFrame())
            CycleView(shift);
    }

    private void UpdateInteriorLook(float dt)
    {
        bool looking = currentView == View.Interior && Input.GetMouseButton(1);
        if (looking != lookingAround)
        {
            lookingAround = looking;
            if (looking)
            {
                cursorBeforeLook = Cursor.lockState;
                Cursor.lockState = CursorLockMode.Locked;
            }
            else
            {
                Cursor.lockState = cursorBeforeLook;
            }
        }

        if (looking)
        {
            lookYaw = Mathf.Clamp(lookYaw + Input.GetAxis("Mouse X") * lookSensitivity, -interiorMaxYaw, interiorMaxYaw);
            lookPitch = Mathf.Clamp(lookPitch - Input.GetAxis("Mouse Y") * lookSensitivity, -interiorMaxPitch, interiorMaxPitch);
        }
        else
        {
            // The stick sets a look angle. Releasing it returns to straight ahead.
            bool interior = currentView == View.Interior;
            Vector2 stick = interior && Gamepad.current != null
                ? Gamepad.current.rightStick.ReadValue() : Vector2.zero;
            float k = interior ? 1f - Mathf.Exp(-lookReturnSpeed * dt) : 1f;
            lookYaw = Mathf.Lerp(lookYaw, stick.x * interiorMaxYaw, k);
            lookPitch = Mathf.Lerp(lookPitch, -stick.y * interiorMaxPitch, k);
        }
    }

    private void UpdateZoom(float dt)
    {
        // Zoom only exists in the interior view. Every other view is left exactly as it was.
        if (currentView != View.Interior)
        {
            zoomTarget = 1f;
            zoom = 1f;
            return;
        }

        float scroll = Input.mouseScrollDelta.y;
        if (scroll != 0f && (Input.GetMouseButton(1) || !zoomNeedsRightClick))
            zoomTarget = Mathf.Clamp(zoomTarget * Mathf.Exp(scroll * zoomSpeed), 1f, maxZoom);
        // Letting go of the right mouse button pops the zoom back, like the interior look-around.
        if (zoomReturnsOnRelease && Input.GetMouseButtonUp(1))
            zoomTarget = 1f;
        zoom = Mathf.Lerp(zoom, zoomTarget, 1f - Mathf.Exp(-zoomSmoothing * dt));
    }

    // Narrows the lens by the zoom factor, so 2x really shows half the width. Interior view only.
    private float ZoomedFov(float fov)
    {
        if (currentView != View.Interior || zoom <= 1.0001f) return fov;
        return 2f * Mathf.Atan(Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) / zoom) * Mathf.Rad2Deg;
    }

    private void CycleView(bool random)
    {
        int viewCount = (int)View.Interior + 1;
        int steps = random ? Random.Range(1, viewCount) : 1;
        SelectView((View)(((int)currentView + steps) % viewCount));
    }

    private void SelectView(View next)
    {
        if (next == currentView) return;
        bool wasMounted = IsMounted;
        currentView = next;
        if (!wasMounted && IsMounted)
        {
            chaseParent = transform.parent;
            chaseNearClip = cam.nearClipPlane;
            transform.SetParent(target, true);
        }
        else if (wasMounted && !IsMounted)
        {
            transform.SetParent(chaseParent, true);
            cam.nearClipPlane = chaseNearClip;
        }
        SnapToTarget();
    }

    private void ApplyMount()
    {
        Camera mountCam = currentView == View.Hood ? hoodCamera :
            currentView == View.Roof ? roofCamera : currentView == View.Interior ? interiorCamera : null;
        if (mountCam != null && mountCam != cam)
        {
            transform.SetPositionAndRotation(mountCam.transform.position, mountCam.transform.rotation);
            if (currentView == View.Interior)
                transform.rotation *= Quaternion.Euler(lookPitch, lookYaw, 0f);
            cam.fieldOfView = mountCam.fieldOfView;
            cam.nearClipPlane = mountCam.nearClipPlane;
            return;
        }

        if (currentView == View.Interior)
        {
            transform.SetLocalPositionAndRotation(interiorPosition, Quaternion.Euler(interiorRotation) * Quaternion.Euler(lookPitch, lookYaw, 0f));
            cam.nearClipPlane = 0.05f;
            cam.fieldOfView = interiorFov;
            return;
        }

        // Keep key 3 available on stages without a separate hood mount.
        if (currentView == View.Hood)
        {
            transform.SetLocalPositionAndRotation(new Vector3(0f, 0.88f, 0.97f), Quaternion.Euler(5f, 0f, 0f));
            cam.nearClipPlane = 0.035f;
            cam.fieldOfView = 65f;
            return;
        }

        // E36 body-local offsets put the bumper lens ahead of the grille and the roof lens above the skin.
        bool bumper = currentView == View.Bumper;
        transform.SetLocalPositionAndRotation(
            bumper ? new Vector3(0f, 0.34f, 2.45f) : new Vector3(0f, 1.65f, -0.22f),
            Quaternion.Euler(bumper ? 0f : 5f, 0f, 0f));
        cam.nearClipPlane = 0.05f;
        cam.fieldOfView = bumper ? 68f : 64f;
    }

#if UNITY_EDITOR
    // Frame the shot in the Scene view, then right-click this component's header and pick this entry.
    [ContextMenu("Set Interior from Scene View")]
    private void SetInteriorFromSceneView()
    {
        var sceneView = UnityEditor.SceneView.lastActiveSceneView;
        if (sceneView == null || target == null)
        {
            Debug.LogWarning("[FollowCamera] Open a Scene view and assign the Target first.", this);
            return;
        }

        UnityEditor.Undo.RecordObject(this, "Set Interior view");
        Transform view = sceneView.camera.transform;
        interiorPosition = target.InverseTransformPoint(view.position);
        interiorRotation = (Quaternion.Inverse(target.rotation) * view.rotation).eulerAngles;
        interiorFov = Mathf.Clamp(sceneView.camera.fieldOfView, 40f, 100f);
    }
#endif

    private void LateUpdate()
    {
        if (freeCamera == this) return;
        if (BindEnabledVehicle()) SnapToTarget();
        UpdateView(Time.deltaTime);
        if (!mirrors) return;
        if (currentView == View.Interior && cam.isActiveAndEnabled) mirrors.Show(cam);
        else mirrors.Hide();
    }

    private void UpdateView(float dt)
    {
        if (dt <= 0f)
        {
            if (windSource != null) windSource.volume = 0f;
            return;
        }
        // A stage restart or recovery can move the car across the map in one frame.
        if ((target.position - lastTargetPosition).sqrMagnitude > 100f)
            SnapToTarget();

        float speed = vehicleBody != null ? vehicleBody.linearVelocity.magnitude :
            Vector3.Distance(target.position, lastTargetPosition) / dt;
        lastTargetPosition = target.position;
        smoothedSpeed = Mathf.Lerp(smoothedSpeed, speed, 1f - Mathf.Exp(-5f * dt));
        // Filter changes in road speed so wheelspin and shifts cannot kick the lens.
        float load = Mathf.Clamp((smoothedSpeed - previousSpeed) / (dt * 9.81f), -1f, 1f);
        accelerationLoad = Mathf.Lerp(accelerationLoad, load, 1f - Mathf.Exp(-5f * dt));
        previousSpeed = smoothedSpeed;
        PeripheralBlur = peripheralBlurStrength * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10f, 48f, smoothedSpeed));
        float intensity = SpeedIntensity();
        float airflow = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8f, 50f, smoothedSpeed));
        if (windSource != null)
        {
            float volume = windVolume * airflow * (IsMounted ? 1f : 0.82f);
            windSource.volume = Mathf.Lerp(windSource.volume, volume, 1f - Mathf.Exp(-8f * dt));
            windSource.pitch = Mathf.Lerp(0.78f, 1.24f, airflow);
            if (windSource.volume > 0.001f && !windSource.isPlaying && !AudioListener.pause)
                windSource.Play();
            else if (windSource.volume <= 0.001f && windSource.isPlaying)
                windSource.Stop();
        }
        float lensFraction = ChaseLensFraction();
        float streakAmount = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(15f, 48f, smoothedSpeed));
        if (streaks != null)
            streaks.Advance(speedStreakStrength * streakAmount * 0.30f, dt);

        if (IsMounted)
        {
            ApplyMount();
            cam.fieldOfView = ZoomedFov(cam.fieldOfView);
            return;
        }

        if (currentView != View.Normal)
        {
            float targetFov = baseFov + fovBoost * (lensFraction + 0.15f * accelerationLoad);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1f - Mathf.Exp(-4f * dt));
        }

        if (currentView == View.Chase)
        {
            PlaceRigidChase();
            return;
        }

        float heading = target.eulerAngles.y;
        if (vehicleBody != null)
        {
            Vector3 travel = Vector3.ProjectOnPlane(vehicleBody.linearVelocity, Vector3.up);
            if (Vector3.Dot(travel, target.forward) > 0f)
            {
                float travelYaw = Mathf.Atan2(travel.x, travel.z) * Mathf.Rad2Deg;
                float slip = Mathf.Clamp(Mathf.DeltaAngle(heading, travelYaw), -20f, 20f);
                heading += slip * 0.6f * Mathf.InverseLerp(4f, 16f, travel.magnitude);
            }
        }
        currentYaw = Mathf.LerpAngle(currentYaw, heading, 1f - Mathf.Exp(-rotationSmoothing * dt));
        if (currentView == View.Normal)
        {
            PlaceNormal(1f - Mathf.Exp(-positionSmoothing * dt));
            return;
        }
        // Damp the mount offset independently of the car's forward motion.
        chaseOffset = Vector3.Lerp(chaseOffset, GetFarChaseOffset(highSpeedPullback * intensity + 0.65f * accelerationLoad),
            1f - Mathf.Exp(-positionSmoothing * dt));
        Vector3 anchor = target.position;
        chaseAnchorHeight = Mathf.Lerp(chaseAnchorHeight, anchor.y, 1f - Mathf.Exp(-7f * dt));
        anchor.y = chaseAnchorHeight - 0.28f * lensFraction;
        transform.position = anchor + chaseOffset;
        // Lead into a tightening corner a little, even before the chase mount swings round.
        float turnLead = vehicleBody != null ? Mathf.Clamp(vehicleBody.angularVelocity.y * Mathf.Rad2Deg * 0.18f, -12f, 12f) : 0f;
        Vector3 direction = Quaternion.Euler(0f, heading + turnLead, 0f) * Vector3.forward;
        direction.y = Mathf.Clamp(target.forward.y, -0.22f, 0.22f);
        float lead = chaseLookAhead * Mathf.Lerp(0.25f, 1f, lensFraction);
        if (vehicleBody != null && Vector3.Dot(vehicleBody.linearVelocity, target.forward) < -1f) lead = 0f;
        sightline = Vector3.Lerp(sightline, direction * lead, 1f - Mathf.Exp(-4f * dt));
        transform.LookAt(anchor + Vector3.up * lookHeight + sightline, Vector3.up);

        // Apply vibration to this frame's clean mount pose so it cannot drift.
        float phase = Time.time * 12f;
        float pitch = 2f * Mathf.PerlinNoise(phase, 1.7f) - 1f;
        float yaw = 2f * Mathf.PerlinNoise(3.1f, phase * 0.72f) - 1f;
        float shake = vibrationDegrees * intensity * 0.45f;
        transform.Rotate(new Vector3(pitch, yaw * 0.55f, 0f) * shake);
    }

    private float SpeedFraction => Mathf.Clamp01(smoothedSpeed / Mathf.Max(1f, speedForMaxFov));
    private float SpeedIntensity() => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, SpeedFraction));
    private float ChaseLensFraction() => chaseFullFovKmh > 0f
        ? Mathf.SmoothStep(0f, 1f, smoothedSpeed * 3.6f / chaseFullFovKmh)
        : SpeedFraction;

    private void PlaceNormal(float response)
    {
        // Rotate the starting offset and aim together on hills. Use the interpolated
        // car position so vertical lag cannot pull the camera down during a climb.
        float pitch = -Mathf.Asin(Mathf.Clamp(target.forward.y, -.32f, .32f)) * Mathf.Rad2Deg;
        normalPitch = Mathf.Lerp(normalPitch, pitch, response);
        Quaternion slope = Quaternion.Euler(normalPitch, currentYaw, 0f);
        Vector3 offset = slope * new Vector3(0f, height, -distance);
        Vector3 aim = slope * new Vector3(0f, lookHeight, chaseLookAhead * .25f);
        transform.SetPositionAndRotation(target.position + offset, Quaternion.LookRotation(aim - offset, Vector3.up));
        cam.fieldOfView = baseFov;
    }

    private void PlaceRigidChase()
    {
        // Follow the chassis heading and the slope immediately, keeping the horizon level.
        transform.position = target.position - target.forward * (distance * rigidChaseScale) + Vector3.up * (height * rigidChaseScale);
        transform.LookAt(target.position + Vector3.up * lookHeight, Vector3.up);
    }

    private Vector3 GetFarChaseOffset(float pullback = 0f)
    {
        Quaternion yawOnly = Quaternion.Euler(0f, currentYaw, 0f);
        float trail = distance + pullback + 2.8f;
        // Keep the lens above the road on descents and follow the grade on climbs.
        float grade = Mathf.Clamp(target.forward.y, -0.25f, 0.25f);
        return yawOnly * Vector3.back * trail +
            Vector3.up * (height + 1.15f - trail * grade * 0.85f);
    }
}
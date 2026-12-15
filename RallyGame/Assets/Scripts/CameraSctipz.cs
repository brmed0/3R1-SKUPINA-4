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
    [Tooltip("The positioned hood camera. If empty, use Camera (2) in this scene.")]
    [SerializeField] private Camera hoodCamera;
    [Tooltip("Cycle views with C or Gamepad Y/Triangle. Hold Shift+C to choose a different view at random.")]
    [SerializeField] private KeyCode switchViewKey = KeyCode.C;

    [SerializeField, Range(0f, 1f)] private float speedStreakStrength = 0.85f;
    private RallySpeedStreaks streaks;
    private Rigidbody vehicleBody;
    private Camera cam;
    private InputActionMap cameraActions;
    private InputAction cameraCycleAction;
    private enum View { Normal, Chase, Hood, Bumper, Roof, FarChase }
    private View currentView = View.Normal;
    private bool IsMounted => currentView == View.Hood || currentView == View.Bumper || currentView == View.Roof;
    private float chaseNearClip;
    private float chaseFov;
    private Transform chaseParent;
    private float currentYaw;
    private float chaseAnchorHeight;
    private Vector3 chaseOffset;
    private Vector3 sightline;
    private Vector3 lastTargetPosition;
    private float smoothedSpeed;
    private float previousSpeed;
    private float accelerationLoad;
    public float PeripheralBlur { get; private set; }

    private void Awake()
    {
        cam = GetComponent<Camera>();

        if (target == null)
        {
            Debug.LogError("[FollowCamera] Drag your car into the Target slot.", this);
            enabled = false;
            return;
        }

        vehicleBody = target.GetComponentInParent<Rigidbody>();

        if (hoodCamera == null)
        {
            foreach (Camera candidate in FindObjectsByType<Camera>(FindObjectsInactive.Include))
            {
                if (candidate != cam && candidate.gameObject.scene == gameObject.scene &&
                    string.Equals(candidate.name.Replace(" ", ""), "Camera(2)", System.StringComparison.OrdinalIgnoreCase))
                {
                    hoodCamera = candidate;
                    break;
                }
            }
        }

        if (hoodCamera != null && hoodCamera != cam)
        {
            // Keep rendering through the gameplay camera so its HUD, display and effects follow both views.
            if (!hoodCamera.transform.IsChildOf(target))
                hoodCamera.transform.SetParent(target, true);
            hoodCamera.enabled = false;
            if (hoodCamera.TryGetComponent(out FollowCamera duplicateFollow) && duplicateFollow != this)
                duplicateFollow.enabled = false;
            if (hoodCamera.TryGetComponent(out AudioListener hoodListener) && hoodListener.isActiveAndEnabled)
            {
                foreach (AudioListener listener in FindObjectsByType<AudioListener>())
                    if (listener != hoodListener && listener.isActiveAndEnabled)
                    {
                        hoodListener.enabled = false;
                        break;
                    }
            }
        }
    }

    private void Start()
    {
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

        if (currentView == View.Chase)
        {
            PlaceRigidChase();
            return;
        }

        currentYaw = target.eulerAngles.y;

        // Start right behind the car instead of flying in from wherever the camera was.
        chaseAnchorHeight = target.position.y;
        sightline = Vector3.zero;
        chaseOffset = GetChaseOffset();
        transform.position = target.position + chaseOffset;
        transform.LookAt(target.position + Vector3.up * lookHeight);
    }

    private void Update()
    {
        bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        if (!shift)
        {
            for (int i = 0; i <= (int)View.FarChase; i++)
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

    private void CycleView(bool random)
    {
        View next = currentView;
        bool hasHood = hoodCamera != null && hoodCamera != cam;
        int viewCount = (int)View.FarChase + 1;
        int steps = random ? Random.Range(1, hasHood ? viewCount : viewCount - 1) : 1;
        for (int i = 0; i < steps; i++)
        {
            next = (View)(((int)next + 1) % viewCount);
            if (next == View.Hood && !hasHood) next = View.Bumper;
        }

        SelectView(next);
    }

    private void SelectView(View next)
    {
        if (next == currentView || (next == View.Hood && (hoodCamera == null || hoodCamera == cam))) return;
        bool wasMounted = IsMounted;
        currentView = next;
        if (!wasMounted && IsMounted)
        {
            chaseParent = transform.parent;
            chaseNearClip = cam.nearClipPlane;
            chaseFov = cam.fieldOfView;
            transform.SetParent(target, true);
        }
        else if (wasMounted && !IsMounted)
        {
            transform.SetParent(chaseParent, true);
            cam.nearClipPlane = chaseNearClip;
            cam.fieldOfView = chaseFov;
        }
        SnapToTarget();
    }

    private void ApplyMount()
    {
        if (currentView == View.Hood && hoodCamera != null)
        {
            transform.SetPositionAndRotation(hoodCamera.transform.position, hoodCamera.transform.rotation);
            cam.fieldOfView = hoodCamera.fieldOfView;
            cam.nearClipPlane = hoodCamera.nearClipPlane;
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

    private void LateUpdate() => UpdateView(Time.deltaTime);

    private void UpdateView(float dt)
    {
        if (dt <= 0f)
        {
            if (windSource != null) windSource.volume = 0f;
            return;
        }
        float speed = vehicleBody != null ? vehicleBody.linearVelocity.magnitude :
            Vector3.Distance(target.position, lastTargetPosition) / dt;
        lastTargetPosition = target.position;
        smoothedSpeed = Mathf.Lerp(smoothedSpeed, speed, 1f - Mathf.Exp(-5f * dt));
        // Filter changes in road speed so wheelspin and shifts cannot kick the lens.
        float load = Mathf.Clamp((smoothedSpeed - previousSpeed) / (dt * 9.81f), -1f, 1f);
        accelerationLoad = Mathf.Lerp(accelerationLoad, load, 1f - Mathf.Exp(-5f * dt));
        previousSpeed = smoothedSpeed;
        PeripheralBlur = peripheralBlurStrength * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10f, 48f, smoothedSpeed));
        float speedFraction = Mathf.Clamp01(smoothedSpeed / Mathf.Max(1f, speedForMaxFov));
        float intensity = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, speedFraction));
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
        float lensFraction = chaseFullFovKmh > 0f
            ? Mathf.SmoothStep(0f, 1f, smoothedSpeed * 3.6f / chaseFullFovKmh)
            : speedFraction;
        float streakAmount = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(15f, 48f, smoothedSpeed));
        if (streaks != null)
            streaks.Advance(speedStreakStrength * streakAmount * 0.30f, dt);

        if (IsMounted)
        {
            ApplyMount();
            return;
        }

        float targetFov = baseFov + fovBoost * (lensFraction + 0.15f * accelerationLoad);
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1f - Mathf.Exp(-4f * dt));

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
        // Damp the mount offset independently of the car's forward motion.
        chaseOffset = Vector3.Lerp(chaseOffset, GetChaseOffset(highSpeedPullback * intensity + 0.65f * accelerationLoad),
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

    private void PlaceRigidChase()
    {
        // Follow the chassis heading and the slope immediately, keeping the horizon level.
        transform.position = target.position - target.forward * distance + Vector3.up * height;
        transform.LookAt(target.position + Vector3.up * lookHeight, Vector3.up);
    }

    private Vector3 GetChaseOffset(float pullback = 0f)
    {
        Quaternion yawOnly = Quaternion.Euler(0f, currentYaw, 0f);
        bool far = currentView == View.FarChase;
        return yawOnly * Vector3.back * (distance + pullback + (far ? 2.8f : 0f)) +
            Vector3.up * (height + (far ? 1.15f : 0f));
    }
}
using UnityEngine;

// Chase camera that stays behind the car.
// Attach to the Main Camera (NOT as a child of the car) and drag the car into "Target".
[RequireComponent(typeof(Camera))]
public class FollowCamera : MonoBehaviour
{
    [SerializeField] private Transform target;

    [Header("Position")]
    [SerializeField] private float distance = 6f;
    [SerializeField] private float height = 2.5f;
    [SerializeField] private float lookHeight = 1f;

    [Header("Smoothing")]
    [Tooltip("Higher = camera sticks to its spot more tightly.")]
    [SerializeField] private float positionSmoothing = 10f;
    [Tooltip("Higher = camera swings behind the car faster. Lower = more drift view.")]
    [SerializeField] private float rotationSmoothing = 3f;

    [Header("Speed FOV (set boost to 0 to turn off)")]
    [SerializeField] private float baseFov = 60f;
    [SerializeField] private float fovBoost = 12f;
    [SerializeField] private float speedForMaxFov = 40f; // m/s (about 144 km/h)

    [Header("Hood view")]
    [Tooltip("The positioned hood camera. If empty, use Camera (2) in this scene.")]
    [SerializeField] private Camera hoodCamera;
    [SerializeField] private KeyCode switchViewKey = KeyCode.C;

    private Camera cam;
    private bool hoodView;
    private float chaseNearClip;
    private float chaseFov;
    private float currentYaw;
    private Vector3 lastTargetPosition;
    private float smoothedSpeed;

    private void Awake()
    {
        cam = GetComponent<Camera>();

        if (target == null)
        {
            Debug.LogError("[FollowCamera] Drag your car into the Target slot.", this);
            enabled = false;
            return;
        }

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

    private void Start() => SnapToTarget();

    public void SnapToTarget()
    {
        if (target == null) return;
        if (hoodView && hoodCamera != null)
        {
            transform.SetPositionAndRotation(hoodCamera.transform.position, hoodCamera.transform.rotation);
            return;
        }

        currentYaw = target.eulerAngles.y;
        lastTargetPosition = target.position;
        smoothedSpeed = 0f;

        // Start right behind the car instead of flying in from wherever the camera was.
        transform.position = GetDesiredPosition();
        transform.LookAt(target.position + Vector3.up * lookHeight);
    }

    private void Update()
    {
        if (hoodCamera != null && hoodCamera != cam && Input.GetKeyDown(switchViewKey))
            ToggleView();
    }

    private void ToggleView()
    {
        hoodView = !hoodView;
        if (hoodView)
        {
            chaseNearClip = cam.nearClipPlane;
            chaseFov = cam.fieldOfView;
            cam.nearClipPlane = hoodCamera.nearClipPlane;
            cam.fieldOfView = hoodCamera.fieldOfView;
        }
        else
        {
            cam.nearClipPlane = chaseNearClip;
            cam.fieldOfView = chaseFov;
        }
        SnapToTarget();
    }

    private void LateUpdate()
    {
        if (hoodView && hoodCamera != null)
        {
            SnapToTarget();
            return;
        }

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // Follow the car's heading only (ignores pitch and roll).
        currentYaw = Mathf.LerpAngle(currentYaw, target.eulerAngles.y, 1f - Mathf.Exp(-rotationSmoothing * dt));

        // Move behind the car.
        transform.position = Vector3.Lerp(
            transform.position,
            GetDesiredPosition(),
            1f - Mathf.Exp(-positionSmoothing * dt));

        transform.LookAt(target.position + Vector3.up * lookHeight);

        // Widen the FOV as the car speeds up.
        float speed = (target.position - lastTargetPosition).magnitude / dt;
        lastTargetPosition = target.position;
        smoothedSpeed = Mathf.Lerp(smoothedSpeed, speed, 1f - Mathf.Exp(-5f * dt));

        float targetFov = baseFov + fovBoost * Mathf.Clamp01(smoothedSpeed / speedForMaxFov);
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1f - Mathf.Exp(-4f * dt));
    }

    private Vector3 GetDesiredPosition()
    {
        Quaternion yawOnly = Quaternion.Euler(0f, currentYaw, 0f);
        return target.position - yawOnly * Vector3.forward * distance + Vector3.up * height;
    }
}
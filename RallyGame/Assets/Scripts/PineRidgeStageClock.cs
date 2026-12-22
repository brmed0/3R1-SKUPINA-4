using TMPro;
using UnityEngine;

public sealed class PineRidgeStageClock : MonoBehaviour
{
    [SerializeField] private Transform car;
    [SerializeField] private UnityEngine.UI.Image distanceFill;
    private Vector3[] centerline;
    private float[] distances;
    private float startDistance, finishDistance;
    [SerializeField] private Transform startLine;
    [SerializeField] private Transform finishLine;
    [SerializeField] private StopwatchTimer timer;
    [SerializeField, Min(1f)] private float gateHalfWidth = 5.2f;
    [SerializeField] private Transform[] checkpoints = System.Array.Empty<Transform>();
    [SerializeField] private MeshCollider road;
    [SerializeField] private WheelCollider[] wheels;
    [SerializeField] private TMP_Text penaltyText;
    [SerializeField] private TMP_Text bestText;
    [SerializeField] private bool allowStageRestart = true;
    [SerializeField] private PaceNoteTrack paceNotes;

    private const int OffTrackPenaltySeconds = 5;
    private const double EdgeGraceSeconds = 0.3;
    private Vector3 lastRoadPoint;
    private Vector3 gridPosition, previousPosition;
    private Quaternion gridRotation;
    private double startedAt, edgeChangedAt;
    private bool initialized, wasOutside, excursionCharged;

    public int CheckpointsCleared { get; private set; }
    public int CheckpointCount => checkpoints.Length;
    public bool Running { get; private set; }
    public bool Finished { get; private set; }
    public bool MissedCheckpoint { get; private set; }
    public float PenaltySeconds { get; private set; }
    public float ElapsedSeconds => timer != null ? timer.ElapsedSeconds : 0f;
    public float? BestSeconds { get; private set; }

    private void OnEnable()
    {
        // Older open scenes may still have the original unbound HUD.
        if (!distanceFill && timer)
        {
            var canvas = timer.GetComponentInParent<Canvas>();
            var fill = canvas ? canvas.transform.Find("Distance Bar/Fill") : null;
            if (fill) distanceFill = fill.GetComponent<UnityEngine.UI.Image>();
        }
        if (!distanceFill || !road) return;
        var bar = (RectTransform)distanceFill.transform.parent;
        bar.anchorMin = bar.anchorMax = new Vector2(.5f, 1f);
        bar.anchoredPosition = new Vector2(bar.anchoredPosition.x, -10f);
        var scale = bar.localScale;
        scale.y = .08f;
        bar.localScale = scale;
        distanceFill.fillOrigin = (int)UnityEngine.UI.Image.OriginHorizontal.Left;
        if (road.sharedMesh && road.sharedMesh.isReadable) PrepareDistances();
    }

    private void Start()
    {
        if (car == null || startLine == null || finishLine == null || timer == null || road == null || wheels == null || wheels.Length != 4)
        {
            enabled = false;
            return;
        }
        if (!initialized) ResetRun();
    }

    private void PrepareDistances()
    {
        Mesh mesh = road.sharedMesh;
        int width = mesh.name == "Road Mesh" ? 8 : 3;
        Vector3[] vertices = mesh.vertices;
        int count = vertices.Length / width;
        centerline = new Vector3[count];
        distances = new float[count];
        for (int i = 0; i < count; i++)
        {
            int middle = i * width + width / 2;
            centerline[i] = road.transform.TransformPoint((vertices[middle] + vertices[middle - 1 + width % 2]) * .5f);
            if (i > 0) distances[i] = distances[i - 1] + Vector3.Distance(centerline[i], centerline[i - 1]);
        }
        startDistance = GateDistance(startLine);
        finishDistance = GateDistance(finishLine);
    }

    private float GateDistance(Transform gate)
    {
        float closest = float.PositiveInfinity, result = 0f;
        for (int i = 0; i < centerline.Length - 1; i++)
        {
            Vector3 delta = centerline[i + 1] - centerline[i];
            float t = Mathf.Clamp01(Vector3.Dot(gate.position - centerline[i], delta) / Mathf.Max(.0001f, delta.sqrMagnitude));
            float error = (centerline[i] + delta * t - gate.position).sqrMagnitude;
            if (error >= closest) continue;
            closest = error;
            result = Mathf.Lerp(distances[i], distances[i + 1], t);
        }
        return result;
    }

    private void UpdateProgress(RaycastHit hit)
    {
        if (!distanceFill || centerline == null || centerline.Length < 2) return;
        // Both stage collision meshes have two strips of two triangles per row.
        int i = Mathf.Clamp(hit.triangleIndex / 4, 0, centerline.Length - 2);
        Vector3 tangent = (centerline[i + 1] - centerline[i]).normalized;
        float along = distances[i] + Vector3.Dot(car.position - centerline[i], tangent);
        distanceFill.fillAmount = Mathf.InverseLerp(startDistance, finishDistance, along);
    }

    public void ResetRun()
    {
        if (car == null || timer == null) return;
        initialized = true;
        lastRoadPoint = gridPosition = previousPosition = car.position;
        gridRotation = car.rotation;
        Running = Finished = MissedCheckpoint = false;
        wasOutside = excursionCharged = false;
        CheckpointsCleared = 0;
        PenaltySeconds = 0f;
        if (distanceFill) distanceFill.fillAmount = 0f;
        timer.StopTimer();
        timer.ResetTimer();
        if (penaltyText != null) penaltyText.transform.parent.gameObject.SetActive(false);
        if (bestText != null) bestText.transform.parent.gameObject.SetActive(BestSeconds.HasValue);
    }

    private void OnDisable()
    {
        if (penaltyText != null) penaltyText.transform.parent.gameObject.SetActive(false);
        if (bestText != null) bestText.transform.parent.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (Time.timeScale > 0 && Input.GetKeyDown(KeyCode.T)) RestartStage();
    }

    public void RestartStage()
    {
        if (!allowStageRestart) return;
        car.GetComponent<WhellContoll>().ResetVehiclePose(gridPosition, gridRotation);
        if (paceNotes != null) paceNotes.Restart();
        ResetRun();
    }

    public bool RecoverCar(WhellContoll vehicle)
    {
        if (!initialized || car != vehicle.transform || !road) return false;
        Vector3 position = gridPosition;
        Quaternion rotation = gridRotation;
        Mesh lane = road.sharedMesh;
        if ((Running || Finished) && lane && lane.isReadable)
        {
            // Pine Ridge uses three vertices per cross-section, the proving ground uses eight.
            int width = lane.name == "Road Mesh" ? 8 : 3;
            Vector3[] vertices = lane.vertices;
            int rows = vertices.Length / width;
            Vector3 Center(int row)
            {
                int i = row * width;
                return road.transform.TransformPoint((vertices[i + (width - 1) / 2] + vertices[i + width / 2]) * .5f);
            }

            // Recover on the last section driven, even if a crash carries us near a different bend.
            float best = float.PositiveInfinity;
            int nearest = 0;
            for (int i = 0; i < rows; i++)
            {
                float distance = (Center(i) - lastRoadPoint).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = i;
            }
            if (rows >= 3)
            {
                int row = Mathf.Clamp(nearest, 1, rows - 2);
                Vector3 center = Center(row);
                Vector3 forward = Center(row + 1) - Center(row - 1);
                Vector3 across = road.transform.TransformVector(vertices[row * width + width - 1] - vertices[row * width]);
                Vector3 up = Vector3.Cross(forward, across).normalized;
                if (up.y < 0f) up = -up;
                rotation = Quaternion.LookRotation(forward, up);
                position = vehicle.RoadPosePosition(center, rotation);
            }
        }
        vehicle.ResetVehiclePose(position, rotation);
        previousPosition = position; // Teleporting cannot cross a timing gate.
        return true;
    }

    private void FixedUpdate() => Tick(Time.fixedTimeAsDouble);

    private void Tick(double now)
    {
        if (Finished || !initialized) return;
        Vector3 position = car.position;
        if (!Running)
        {
            if (!Crossed(startLine, position))
            {
                previousPosition = position;
                return;
            }
            startedAt = now;
            Running = true;
        }

        if (CheckpointsCleared < CheckpointCount && Crossed(checkpoints[CheckpointsCleared], position))
            CheckpointsCleared++;
        UpdateOffTrackPenalty(now);

        float total = Mathf.Max(0f, (float)(now - startedAt)) + PenaltySeconds;
        timer.SetStageTime(total);
        if (Crossed(finishLine, position))
        {
            Running = false;
            Finished = true;
            if (distanceFill) distanceFill.fillAmount = 1f;
            MissedCheckpoint = CheckpointsCleared != CheckpointCount;
            if (MissedCheckpoint) timer.SetMessage("DNF");
            else if (!BestSeconds.HasValue || total < BestSeconds.Value)
            {
                BestSeconds = total;
                if (bestText != null)
                {
                    bestText.text = StopwatchTimer.FormatTime(total);
                    bestText.transform.parent.gameObject.SetActive(true);
                }
            }
        }

        previousPosition = position;
    }

    private void UpdateOffTrackPenalty(double now)
    {
        bool outside = true;
        foreach (var wheel in wheels)
        {
            // Project onto the stage road so a jump over the road still counts as on track.
            Vector3 hub = wheel.transform.TransformPoint(wheel.center);
            if (road.Raycast(new Ray(hub + Vector3.up * 2f, Vector3.down), out RaycastHit contact, Mathf.Infinity))
            {
                lastRoadPoint = contact.point;
                UpdateProgress(contact);
                outside = false;
                break;
            }
        }

        if (outside != wasOutside)
        {
            wasOutside = outside;
            edgeChangedAt = now;
        }
        if (now - edgeChangedAt < EdgeGraceSeconds) return;
        if (!outside)
        {
            excursionCharged = false;
            return;
        }
        if (excursionCharged) return;

        excursionCharged = true;
        PenaltySeconds += OffTrackPenaltySeconds;
        if (penaltyText != null)
        {
            penaltyText.text = $"+{PenaltySeconds:0} s";
            penaltyText.transform.parent.gameObject.SetActive(true);
        }
    }

    private bool Crossed(Transform gate, Vector3 position)
    {
        float before = Vector3.Dot(previousPosition - gate.position, gate.forward);
        float after = Vector3.Dot(position - gate.position, gate.forward);
        if (before >= 0f || after < 0f || after <= before) return false;

        Vector3 crossing = Vector3.Lerp(previousPosition, position, -before / (after - before));
        Vector3 relative = crossing - gate.position;
        return Mathf.Abs(Vector3.Dot(relative, gate.right)) <= gateHalfWidth &&
            Mathf.Abs(relative.y) <= 3f;
    }
}

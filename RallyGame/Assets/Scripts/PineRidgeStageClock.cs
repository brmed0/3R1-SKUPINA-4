using TMPro;
using UnityEngine;

public sealed class PineRidgeStageClock : MonoBehaviour
{
    [SerializeField] private Transform car;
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

    private void Start()
    {
        if (car == null || startLine == null || finishLine == null || timer == null || road == null || wheels == null || wheels.Length != 4)
        {
            enabled = false;
            return;
        }
        if (!initialized) ResetRun();
    }

    public void ResetRun()
    {
        if (car == null || timer == null) return;
        initialized = true;
        gridPosition = previousPosition = car.position;
        gridRotation = car.rotation;
        Running = Finished = MissedCheckpoint = false;
        wasOutside = excursionCharged = false;
        CheckpointsCleared = 0;
        PenaltySeconds = 0f;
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
            if (road.Raycast(new Ray(hub + Vector3.up * 2f, Vector3.down), out _, Mathf.Infinity))
            {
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

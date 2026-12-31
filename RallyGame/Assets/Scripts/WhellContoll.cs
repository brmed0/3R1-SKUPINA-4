using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Scripting.APIUpdating;

/// <summary>
/// WheelCollider vehicle controller tuned for the European BMW E36 M3 3.2 coupe.
/// The assisted controls keep W/S for drive, brake and reverse. At rest Q selects reverse and E selects first.
/// </summary>
[MovedFrom(true, sourceAssembly: "Assembly-CSharp", sourceClassName: "WheelControll")]
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public class WhellContoll : MonoBehaviour
{
    // =====================================================================
    //  STOCK E36 M3 3.2 TUNE
    // =====================================================================
    private static class Defaults
    {
        public const float CarMass = 1460f;
        public const float FrontWeightShare = 0.52f;
        public const float CenterOfMassHeight = 0.50f;
        public const float Wheelbase = 2.70f;
        public const float FrontTrack = 1.430f;
        public const float RearTrack = 1.451f;
        public const float FrontTireRadius = (17f * 0.0254f + 2f * 0.225f * 0.45f) * 0.5f;
        public const float RearTireRadius = (17f * 0.0254f + 2f * 0.245f * 0.40f) * 0.5f;

        public const float DrivetrainEfficiency = 0.90f;
        public const float ReverseSpeedKmh = 30f;

        // Differential (mild LSD, ~25-30% lock)
        public const float LsdLock = 0.25f;              // 0 = open, 1 = locked
        public const float LsdPreload = 35f;             // Nm
        public const float LsdRamp = 2f;                 // Nm of torque shifted per rpm of wheel speed difference

        // Brakes
        public const float BrakeTorque = 1600f;          // per FRONT wheel
        public const float RearBrakeShare = 0.55f;       // rear torque relative to front (0.55 = ~65% front bias)
        public const float HandbrakePower = 2000f;       // per REAR wheel, still locks them

        // Pedal smoothing (units per second)
        public const float ThrottleRise = 6f;               // gentler pedal, no instant stab
        public const float ThrottleFall = 8f;
        public const float BrakeRise = 6f;
        public const float BrakeFall = 12f;
        public const float HandbrakeRise = 5f;
        public const float HandbrakeFall = 9f;

        // Steering
        public const float MaxSteer = 32f;               // road wheel degrees
        public const float LockToLockTurns = 3f;         // steering wheel turns lock to lock
        public const float SteerSpeed = 1200f;           // now in STEERING WHEEL deg/s
        public const float HighSpeedSteer = 0.2f;           // much calmer steering at speed
        public const float SteerReduceStartKmh = 20f;
        public const float TopSpeedKmh = 200f;           // reference speed for the steering reduction only
        public const float SteerRiseRate = 2.0f;         // input ramp toward the key / stick (units per second)
        public const float SteerReturnRate = 4f;         // input ramp back to center (grows with speed)

        // Tires
        public const float GripFront = 1.31f;                // wider sport tires
        public const float GripRear = 1.34f;                // rear > front = stable, understeers first at the limit
        public const float GripForward = 1.18f;
        public const float SidewaysPeakSlip = 0.173f;     // slip where side grip peaks
        public const float SidewaysSlideSlip = 0.55f;    // slip where the tire is fully sliding
        public const float RearPeakSlip = 0.13f;
        public const float RearSlideSlip = 0.95f;
        public const float SidewaysSlideGrip = 0.84f;    // grip kept when fully sliding (fraction of peak)
        public const float LoadSensitivity = 0.15f;      // more load = less grip per load (weight transfer costs grip)
        public const float CombinedSlipReference = 0.65f; // forward slip where side grip is cut the most
        public const float CombinedSlipGripLoss = 0.29f;  // side grip lost on a locked / fully spinning wheel
        public const float GripResponse = 25f;           // how fast grip follows load / slip (per second)

        // Drift detection (only for IsDrifting + events, it does not change the physics)
        public const float DriftEnterAngle = 12f;
        public const float DriftExitAngle = 8f;
        public const float DriftMinSpeedKmh = 25f;
        public const float DriftExitDelay = 0.2f;

        // Counter-steer assist (0 = off)
        public const float CounterSteerAssist = 0.12f;
        public const float CounterSteerDeadZone = 3f;
        public const float CounterSteerMinKmh = 15f;

        // Stability
        public const float SuspensionTravel = 0.22f;
        public const float SpinDamping = 2.5f;
        public const float AntiRoll = 4200f;
        public const float Downforce = 0f;              // was 30. Small, just calms high speed

        // Resistance
        public const float RollingResistance = 170f;     // N
        public const float RollingResistanceSpeedGain = 0.006f; // extra rolling resistance per m/s
        public const float AirDrag = 0.41f;              // N per (m/s)^2, ~Cd 0.32 x 2.0 m^2

        // Effects
        public const float SkidSlipThreshold = 0.4f;
        public const float SkidFullSlip = 1.2f;
        public const float SquealSmoothing = 12f;

        // Debug
        public const bool ShowDebug = false;
        public const float MaxDriftAngle = 55f;          // only the full scale of the HUD slip bar now
    }

    // =====================================================================
    //  INSPECTOR
    // =====================================================================

    [Header("Wheel Colliders")]
    [SerializeField] private WheelCollider frontRight;
    [SerializeField] private WheelCollider frontLeft;
    [SerializeField] private WheelCollider backRight;
    [SerializeField] private WheelCollider backLeft;

    [Header("Wheel Meshes (optional)")]
    [SerializeField] private Transform frontRightMesh;
    [SerializeField] private Transform frontLeftMesh;
    [SerializeField] private Transform backRightMesh;
    [SerializeField] private Transform backLeftMesh;
    [Tooltip("Use the assigned wheel groups as hub pivots. Leave off for meshes with an off-center pivot.")]
    [SerializeField] private bool useAuthoredWheelPivots;

    [Header("Input (Input System gamepad + legacy keyboard)")]
    [SerializeField] private KeyCode handbrakeKey = KeyCode.Space;
    private bool waitForHandbrakeRelease;
    [Tooltip("Puts the car back on its wheels.")]
    [SerializeField] private KeyCode resetKey = KeyCode.R;

    [Header("European M3 3.2 setup")]
    [Tooltip("Apply the stock road car tune at startup. Turn this off to use the chassis and tire values below.")]
    [SerializeField] private bool useFactoryTune = true;
    [SerializeField, Range(500f, 3000f)] private float carMass = Defaults.CarMass;
    [SerializeField, Range(0.1f, 1f)] private float centerOfMassHeight = Defaults.CenterOfMassHeight;
    [SerializeField, Range(0.3f, 0.7f)] private float frontWeightShare = Defaults.FrontWeightShare;

    [Header("Six speed gearbox and clutch")]
    [SerializeField] private bool automaticShifting = true;
    [SerializeField] private KeyCode shiftUpKey = KeyCode.E;
    [SerializeField] private KeyCode shiftDownKey = KeyCode.Q;
    [Tooltip("Toggle neutral while moving. Press again to select a gear for the current road speed.")]
    [SerializeField] private KeyCode neutralKey = KeyCode.N;
    [SerializeField, Range(0.5f, 1f)] private float drivetrainEfficiency = Defaults.DrivetrainEfficiency;
    [SerializeField, Min(0.1f)] private float shiftDuration = 0.23f;
    [Tooltip("Reverse speed limit in km/h. Remains adjustable with the factory tune enabled.")]
    [SerializeField, Range(5f, 80f)] private float reverseSpeedKmh = Defaults.ReverseSpeedKmh;

    // Rally ratios tuned for 7200 RPM at 45, 70, 95, 125, 160 and 185 km/h on level tarmac.
    private static readonly float[] ForwardRatios = { 5.1058f, 3.3060f, 2.4914f, 1.9233f, 1.5242f, 1.3261f };
    // Downshift speeds from second through sixth, in km/h.
    private static readonly float[] DownshiftKmh = { 42f, 67f, 92f, 122f, 157f };
    private const float RallyTopSpeedKmh = 185f;
    private const float AutomaticUpshiftRpm = 7200f;
    private const float ReverseRatio = 3.89f;
    private const float FinalDrive = 3.23f;
    private const float EngineIdleRpm = 780f;
    public const float PeakPowerRpm = 7400f;
    private const float EngineLimitRpm = 7600f;
    private const float EngineInertia = 0.26f;
    private const float ClutchCapacity = 430f;
    private const float ClutchStiffness = 32f;

    // Estimated full-load curve pinned to 350 Nm at 3250 and 236 kW at 7400.
    private readonly AnimationCurve engineTorqueCurve = new AnimationCurve(
        new Keyframe(0f, 0f), new Keyframe(780f, 135f), new Keyframe(1500f, 230f),
        new Keyframe(2500f, 313f), new Keyframe(3250f, 350f), new Keyframe(4500f, 348f),
        new Keyframe(5500f, 340f), new Keyframe(6500f, 326f), new Keyframe(PeakPowerRpm, 304.5f, -304.5f / PeakPowerRpm, -304.5f / PeakPowerRpm),
        new Keyframe(7600f, 290f), new Keyframe(8000f, 230f));

    [Header("Differential (mild LSD)")]
    [Tooltip("0 = open diff, 1 = locked. E36 LSD is mild.")]
    [SerializeField, Range(0f, 1f)] private float lsdLock = Defaults.LsdLock;
    [SerializeField, Range(0f, 300f)] private float lsdPreload = Defaults.LsdPreload;
    [Tooltip("Nm moved from the faster rear wheel to the slower one, per rpm of difference.")]
    [SerializeField, Range(0f, 20f)] private float lsdRamp = Defaults.LsdRamp;

    [Header("Brakes")]
    [SerializeField] private bool antiLockBrakes = true;
    [Tooltip("Torque per front wheel (Nm).")]
    [SerializeField, Range(0f, 6000f)] private float brakeTorque = Defaults.BrakeTorque;
    [Tooltip("Rear brake torque relative to front. 0.55 = ~65% front bias.")]
    [SerializeField, Range(0.1f, 1.5f)] private float rearBrakeShare = Defaults.RearBrakeShare;
    [Tooltip("Brake torque on each rear wheel while the handbrake is held.")]
    [SerializeField, Range(0f, 8000f)] private float handbrakePower = Defaults.HandbrakePower;

    [Header("Pedal Smoothing (units per second)")]
    [SerializeField, Range(1f, 30f)] private float throttleRiseRate = Defaults.ThrottleRise;
    [SerializeField, Range(1f, 30f)] private float throttleFallRate = Defaults.ThrottleFall;
    [SerializeField, Range(1f, 30f)] private float brakeRiseRate = Defaults.BrakeRise;
    [SerializeField, Range(1f, 30f)] private float brakeFallRate = Defaults.BrakeFall;
    [SerializeField, Range(1f, 30f)] private float handbrakeRiseRate = Defaults.HandbrakeRise;
    [SerializeField, Range(1f, 30f)] private float handbrakeFallRate = Defaults.HandbrakeFall;

    [Header("Steering")]
    [Tooltip("Maximum front wheel angle in degrees.")]
    [SerializeField, Range(10f, 45f)] private float maxSteer = Defaults.MaxSteer;
    [Tooltip("Steering wheel turns from lock to lock. E36 = about 3. Sets the steering ratio.")]
    [SerializeField, Range(1.5f, 5f)] private float steerLockToLockTurns = Defaults.LockToLockTurns;
    [Tooltip("How fast the STEERING WHEEL can be turned (deg/s). Road wheel speed = this / steering ratio.")]
    [SerializeField, Range(300f, 3000f)] private float steerSpeed = Defaults.SteerSpeed;
    [Tooltip("Steering left at the reference top speed, as a fraction of maxSteer. Lower = calmer at speed.")]
    [SerializeField, Range(0.1f, 1f)] private float highSpeedSteer = Defaults.HighSpeedSteer;
    [Tooltip("Speed where steering starts to reduce.")]
    [SerializeField, Range(0f, 100f)] private float steerReduceStartKmh = Defaults.SteerReduceStartKmh;
    [Tooltip("Reference speed where the steering reduction ends. Independent of the rally speed limit.")]
    [SerializeField, Range(40f, 300f)] private float topSpeedKmh = Defaults.TopSpeedKmh;
    [Tooltip("How fast the steering input ramps toward the key / stick (units per second). Lower = lazier.")]
    [SerializeField, Range(0.5f, 10f)] private float steerRiseRate = Defaults.SteerRiseRate;
    [Tooltip("How fast the steering returns to center when released. Grows with speed (self-centering).")]
    [SerializeField, Range(0.5f, 12f)] private float steerReturnRate = Defaults.SteerReturnRate;

    [Header("Tires (1 = Unity default grip, higher = more grip)")]
    [SerializeField, Range(0.5f, 4f)] private float gripFront = Defaults.GripFront;
    [Tooltip("Base sideways grip of the rear tires. Front vs rear is the understeer / oversteer balance.")]
    [SerializeField, Range(0.5f, 4f)] private float gripRear = Defaults.GripRear;
    [SerializeField, Range(0.5f, 4f)] private float gripForward = Defaults.GripForward;
    [Tooltip("Slip where side grip peaks. Higher = tire needs more slip angle before it grips fully.")]
    [SerializeField, Range(0.05f, 0.6f)] private float sidewaysPeakSlip = Defaults.SidewaysPeakSlip;
    [Tooltip("Slip where the tire is fully sliding.")]
    [SerializeField, Range(0.2f, 2f)] private float sidewaysSlideSlip = Defaults.SidewaysSlideSlip;
    [Tooltip("Grip kept when fully sliding, as a fraction of peak. Lower = snappier break-away, harder to catch.")]
    [SerializeField, Range(0.3f, 1f)] private float sidewaysSlideGrip = Defaults.SidewaysSlideGrip;
    [Tooltip("0 = grip scales exactly with load. Higher = weight transfer costs more total grip (lift-off oversteer).")]
    [SerializeField, Range(0f, 0.6f)] private float loadSensitivity = Defaults.LoadSensitivity;
    [Tooltip("Forward slip (wheelspin / lockup) where side grip loss is full.")]
    [SerializeField, Range(0.2f, 2f)] private float combinedSlipReference = Defaults.CombinedSlipReference;
    [Tooltip("Side grip lost on a locked or fully spinning wheel. 0 = none (handbrake will not slide).")]
    [SerializeField, Range(0f, 0.95f)] private float combinedSlipGripLoss = Defaults.CombinedSlipGripLoss;
    [Tooltip("How fast tire grip follows load and slip. Lower = softer, higher = twitchier.")]
    [SerializeField, Range(3f, 80f)] private float gripResponse = Defaults.GripResponse;

    [Header("Drift Detection (HUD + events only)")]
    [Tooltip("Slip angle (degrees) needed to start a drift.")]
    [SerializeField, Range(3f, 45f)] private float driftEnterAngle = Defaults.DriftEnterAngle;
    [Tooltip("Slip angle below which the drift ends (lower than enter = no flicker).")]
    [SerializeField, Range(1f, 30f)] private float driftExitAngle = Defaults.DriftExitAngle;
    [SerializeField, Range(5f, 100f)] private float driftMinSpeedKmh = Defaults.DriftMinSpeedKmh;
    [Tooltip("Seconds the slip must stay low before the drift is declared over.")]
    [SerializeField, Range(0f, 1f)] private float driftExitDelay = Defaults.DriftExitDelay;

    [Header("Counter-Steer Assist (set to 0 to turn off)")]
    [Tooltip("0 = off, 1 = strong. The front wheels are turned toward the direction of travel by (slip angle x this).")]
    [SerializeField, Range(0f, 1f)] private float counterSteerAssist = Defaults.CounterSteerAssist;
    [Tooltip("Slip angle (degrees) below which no counter-steer is applied.")]
    [SerializeField, Range(0f, 10f)] private float counterSteerDeadZone = Defaults.CounterSteerDeadZone;
    [Tooltip("Counter-steer fades in above this speed.")]
    [SerializeField, Range(0f, 60f)] private float counterSteerMinKmh = Defaults.CounterSteerMinKmh;

    [Header("Stability")]
    [Tooltip("Damp yaw only while a rear slide is growing. Zero disables this assist.")]
    [SerializeField, Range(0f, 5f)] private float spinDamping = Defaults.SpinDamping;
    [SerializeField, Range(0.1f, 0.6f)] private float suspensionTravel = Defaults.SuspensionTravel;
    [Tooltip("Anti-roll bar stiffness. Higher = flatter cornering, harder to flip.")]
    [SerializeField, Range(0f, 20000f)] private float antiRoll = Defaults.AntiRoll;
    [Tooltip("Downward force per m/s of speed.")]
    [SerializeField, Range(0f, 150f)] private float downforce = Defaults.Downforce;

    [Header("Resistance")]
    [SerializeField, Range(0f, 600f)] private float rollingResistance = Defaults.RollingResistance;
    [Tooltip("Rolling resistance grows by this fraction per m/s of speed.")]
    [SerializeField, Range(0f, 0.05f)] private float rollingResistanceSpeedGain = Defaults.RollingResistanceSpeedGain;
    [SerializeField, Range(0f, 2f)] private float airDrag = Defaults.AirDrag;

    [Header("Effects (smoke, skid marks, squeal)")]
    [Tooltip("Per-wheel slip where skidding starts (0 on the slip01 scale).")]
    [SerializeField, Range(0.1f, 2f)] private float skidSlipThreshold = Defaults.SkidSlipThreshold;
    [Tooltip("Per-wheel slip where skidding is at maximum (1 on the slip01 scale).")]
    [SerializeField, Range(0.3f, 4f)] private float skidFullSlip = Defaults.SkidFullSlip;
    [Tooltip("How quickly the tire squeal volume follows the slip. Higher = snappier.")]
    [SerializeField, Range(1f, 40f)] private float squealSmoothing = Defaults.SquealSmoothing;

    [Header("Debug")]
    [SerializeField] private bool showDebug = Defaults.ShowDebug;
    [SerializeField] private KeyCode debugToggleKey = KeyCode.F1;
    [Tooltip("Full scale (+/-) of the slip angle bar in the debug HUD.")]
    [SerializeField, Range(20f, 90f)] private float maxDriftAngle = Defaults.MaxDriftAngle;

    // =====================================================================
    //  PUBLIC API (read-only values + events for other scripts)
    // =====================================================================

    public const int FrontLeft = 0;
    public const int FrontRight = 1;
    public const int RearLeft = 2;
    public const int RearRight = 3;

    /// <summary>Per-wheel slip info for smoke / skid marks / sound.</summary>
    public struct WheelSlipData
    {
        public bool grounded;
        public float forwardSlip;
        public float sidewaysSlip;
        /// <summary>0 = gripping, 1 = fully sliding. Use this for smoke, skid marks and sound.</summary>
        public float slip01;
        /// <summary>Vertical load on this tire in Newtons (shows weight transfer).</summary>
        public float load;
        public Vector3 point;
        public Vector3 normal;
    }

    /// <summary>Raised once when a drift begins.</summary>
    public event Action OnDriftStarted;
    /// <summary>Raised when a drift ends. The argument is the drift duration in seconds.</summary>
    public event Action<float> OnDriftEnded;
    /// <summary>Raised every physics step for each wheel (index: FrontLeft, FrontRight, RearLeft, RearRight).</summary>
    public event Action<int, WheelSlipData> OnWheelSlip;

    /// <summary>Speed in km/h (always positive).</summary>
    public float SpeedKmh => speedMS * 3.6f;
    /// <summary>Speed along the car's nose in km/h (negative = reversing).</summary>
    public float ForwardSpeedKmh => forwardSpeedMS * 3.6f;
    /// <summary>Signed slip angle in degrees. Positive = the car travels to the right of where its nose points.</summary>
    public float SlipAngle => slipAngle;
    public float AbsSlipAngle => Mathf.Abs(slipAngle);
    public bool IsDrifting => isDrifting;
    /// <summary>Seconds the current drift has lasted (0 when not drifting).</summary>
    public float DriftDuration => isDrifting ? driftTimer : 0f;
    public float LastDriftDuration => lastDriftDuration;
    public float ThrottleInput => throttleInput;     // -1 (reverse) .. 1 (forward)
    public float SteerInput => steerInput;           // -1 (left) .. 1 (right)
    public bool HandbrakeHeld => handbrakeHeld;
    /// <summary>Average rear side-grip multiplier (1 = normal, below 1 = loose or unloaded).</summary>
    public float RearGripFactor => rearGripFactor;
    /// <summary>0..1, smoothed. Feed it straight into an AudioSource volume.</summary>
    public float TireSquealVolume => squealVolume;
    public float EngineRpm => engineOmega / RpmToRad;
    public float IdleRpm => EngineIdleRpm;
    public float MaxRpm => EngineLimitRpm;
    /// <summary>-1 is reverse, 0 is neutral, and 1 through 6 are forward gears.</summary>
    public int Gear { get; private set; }
    public bool IsShifting => shiftTimeRemaining > 0f;
    internal int ShiftTarget => IsShifting ? selectedGear : Gear;
    private float ShiftInterval => reengagingAfterUpshift ? shiftDuration * 0.75f : shiftDuration;
    internal float ShiftProgress => IsShifting ? Mathf.Clamp01(1f - shiftTimeRemaining / ShiftInterval) : 1f;
    public float Throttle => appliedThrottle;
    public float EngineThrottle { get; private set; }
    public float Brake => brakePedal;
    public float Handbrake => handbrakePedal;
    public float Clutch => clutchTravel;
    public float EngineTorqueNm { get; private set; }
    public float DistanceMeters { get; private set; }
    public WheelSlipData GetWheelSlip(int index) => slipData[index];

    // =====================================================================
    //  PRIVATE STATE
    // =====================================================================

    private const float CoastBrake = 100f;           // now only a standstill hold, engine braking does the rest

    private const float SlipMinSpeed = 2f;           // m/s: below this the slip angle is meaningless
    private const float FlippedUpThreshold = 0.25f;  // transform.up.y below this = car is on its side / roof
    private const float RpmToRad = 0.10471976f;      // 2*pi/60
    private const float SteerReturnSpeedBoost = 2f;  // self-centering is this many times stronger at top speed

    private Rigidbody rb;
    private WheelCollider[] wheels;                 // FL, FR, BL, BR
    private Transform[] meshes;
    private Quaternion[] meshOffset;
    private Vector3[] meshCenterOffset;

    private readonly WheelSlipData[] slipData = new WheelSlipData[4];

    // Keyboard input stays on the existing axes; gamepad input uses Input System actions.
    private float throttleInput, steerInput;
    private bool handbrakeHeld;

    private InputActionMap drivingActions;
    private InputAction throttleAction;
    private InputAction steeringAction;
    private InputAction handbrakeAction;
    private InputAction shiftUpAction, shiftDownAction, neutralAction, resetAction;

    private float appliedThrottle;                  // throttle pedal after smoothing
    private float brakePedal;
    private float handbrakePedal;
    private float steerSmooth;                      // steering input after smoothing (-1..1)

    // motion
    private float speedMS, forwardSpeedMS, slipAngle;
    private float steerAngle;
    private G36Visuals g36Visuals;
    private AuraVehicleVisuals auraVisuals;
    private int groundedCount;

    private bool reverseSelected;
    private bool neutralRequested, manualNeutral;
    private float downshiftDelay;
    private float driveSupport = 1f;
    private bool InReverse => reverseSelected || Gear < 0;
    private const float ReverseIntentSeconds = 0.08f; // plus the normal clutch shift
    private float reverseHoldTime, driveContactTime;
    private bool RearAxleUnloaded => !slipData[RearLeft].grounded && !slipData[RearRight].grounded;
    private bool AutoShiftReady => automaticShifting &&
        manualShiftHold <= 0f && shiftCooldown <= 0f && !reverseSelected && Gear > 0;
    private bool reengagingAfterUpshift;
    private float launchWheelTorque;
    private float engineOmega = EngineIdleRpm * RpmToRad;
    private float clutchEngagement, clutchTravel = 1f, filteredWheelRpm;
    private float shiftTimeRemaining, shiftCooldown, manualShiftHold;
    private int selectedGear, queuedShift;
    private const float NeutralDelay = 0.5f;
    private float stoppedIdleTime;
    private bool limiterActive;
    private float wheelbase, frontTrack;
    private readonly float[] absPressure = { 1f, 1f, 1f, 1f };

    private readonly float[] latGripState = { 1f, 1f, 1f, 1f };
    private readonly float[] fwdGripState = { 1f, 1f, 1f, 1f };
    private readonly float[] contactGrip = { 1f, 1f, 1f, 1f };
    private readonly float[] staticLoad = { 3000f, 3000f, 3000f, 3000f };
    private float rearGripFactor = 1f;
    private float frontGripFactor = 1f;

    // drift state
    private bool isDrifting;
    private float driftTimer, driftExitTimer, lastDriftDuration;

    private float squealVolume;
    private GUIStyle debugLabel;

    private Vector3 Velocity =>
#if UNITY_6000_0_OR_NEWER
        rb.linearVelocity;
#else
        rb.velocity;
#endif

    private float SteeringRatio => steerLockToLockTurns * 360f / (2f * Mathf.Max(maxSteer, 1f));

    // =====================================================================
    //  SETUP
    // =====================================================================

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        // Limit the solver's push out of overlapping barriers.
        rb.maxDepenetrationVelocity = Mathf.Min(rb.maxDepenetrationVelocity, 3f);
        wheels = new[] { frontLeft, frontRight, backLeft, backRight };
        meshes = new[] { frontLeftMesh, frontRightMesh, backLeftMesh, backRightMesh };

        if (!WheelsAreValid())
        {
            enabled = false;
            return;
        }

        rb.interpolation = RigidbodyInterpolation.Interpolate;

        SortAxle(FrontLeft, FrontRight);
        SortAxle(RearLeft, RearRight);
        if (useFactoryTune)
        {
            ApplyFactoryTune();
            FitFactoryGeometry();
        }

        // Only the separate Aura prefab has this component. The E36 stays unchanged.
        auraVisuals = GetComponent<AuraVehicleVisuals>();
        if (auraVisuals)
        {
            useAuthoredWheelPivots = true;
            for (int i = 0; i < wheels.Length; i++)
            {
                meshes[i] = auraVisuals.Wheel(i);
                Vector3 rayTop = meshes[i].position + transform.up * .11f;
                wheels[i].center = wheels[i].transform.InverseTransformPoint(rayTop);
                wheels[i].radius = auraVisuals.WheelRadius;
            }
        }

        wheels[0].ConfigureVehicleSubsteps(5f, 12, 15);

        ApplyCarSetup();
        CacheRailJoints();
        CacheMeshOffsets();
        g36Visuals = GetComponentInChildren<G36Visuals>();
    }

    private void OnDisable()
    {
        StopVibration();
        if (drivingActions != null)
            drivingActions.Disable();

        if (wheels == null)
            return;

        foreach (WheelCollider wheel in wheels)
        {
            if (wheel == null)
                continue;

            wheel.motorTorque = 0f;
            wheel.brakeTorque = 0f;
        }
    }

    // Live tuning applies chassis and tire changes during play.
    private void OnValidate()
    {
        driftExitAngle = Mathf.Min(driftExitAngle, driftEnterAngle);
        skidFullSlip = Mathf.Max(skidFullSlip, skidSlipThreshold + 0.1f);

        sidewaysSlideSlip = Mathf.Max(sidewaysSlideSlip, sidewaysPeakSlip + 0.05f);

        if (Application.isPlaying && enabled && rb != null && wheels != null)
            ApplyCarSetup();
    }

    [ContextMenu("Copy E36 M3 Factory Tune")]
    private void ApplyFactoryTune()
    {
        carMass = Defaults.CarMass;
        centerOfMassHeight = Defaults.CenterOfMassHeight;
        frontWeightShare = Defaults.FrontWeightShare;
        drivetrainEfficiency = Defaults.DrivetrainEfficiency;
        lsdLock = Defaults.LsdLock;
        lsdPreload = Defaults.LsdPreload;
        lsdRamp = Defaults.LsdRamp;
        brakeTorque = Defaults.BrakeTorque;
        rearBrakeShare = Defaults.RearBrakeShare;
        handbrakePower = Defaults.HandbrakePower;
        throttleRiseRate = Defaults.ThrottleRise;
        throttleFallRate = Defaults.ThrottleFall;
        brakeRiseRate = Defaults.BrakeRise;
        brakeFallRate = Defaults.BrakeFall;
        handbrakeRiseRate = Defaults.HandbrakeRise;
        handbrakeFallRate = Defaults.HandbrakeFall;
        maxSteer = Defaults.MaxSteer;
        steerLockToLockTurns = Defaults.LockToLockTurns;
        steerSpeed = Defaults.SteerSpeed;
        highSpeedSteer = Defaults.HighSpeedSteer;
        steerReduceStartKmh = Defaults.SteerReduceStartKmh;
        topSpeedKmh = Defaults.TopSpeedKmh;
        steerRiseRate = Defaults.SteerRiseRate;
        steerReturnRate = Defaults.SteerReturnRate;
        gripFront = Defaults.GripFront;
        gripRear = Defaults.GripRear;
        gripForward = Defaults.GripForward;
        sidewaysPeakSlip = Defaults.SidewaysPeakSlip;
        sidewaysSlideSlip = Defaults.SidewaysSlideSlip;
        sidewaysSlideGrip = Defaults.SidewaysSlideGrip;
        loadSensitivity = Defaults.LoadSensitivity;
        combinedSlipReference = Defaults.CombinedSlipReference;
        combinedSlipGripLoss = Defaults.CombinedSlipGripLoss;
        gripResponse = Defaults.GripResponse;
        counterSteerAssist = Defaults.CounterSteerAssist;
        suspensionTravel = Defaults.SuspensionTravel;
        spinDamping = Defaults.SpinDamping;
        antiRoll = Defaults.AntiRoll;
        downforce = Defaults.Downforce;
        rollingResistance = Defaults.RollingResistance;
        rollingResistanceSpeedGain = Defaults.RollingResistanceSpeedGain;
        airDrag = Defaults.AirDrag;
        showDebug = Defaults.ShowDebug;
    }

    private Vector3 WheelCenter(int index)
    {
        WheelCollider wheel = wheels[index];
        return wheel.transform.TransformPoint(wheel.center);
    }

    private Vector3 AxleCenter(int left, int right) => (WheelCenter(left) + WheelCenter(right)) * 0.5f;

    private void SortAxle(int left, int right)
    {
        bool swapColliders = Vector3.Dot(WheelCenter(right) - WheelCenter(left), transform.right) < 0f;
        if (swapColliders)
            (wheels[left], wheels[right]) = (wheels[right], wheels[left]);

        // Authored hubs can be assigned in a different order from their colliders.
        bool swapVisuals = useAuthoredWheelPivots && meshes[left] && meshes[right]
            ? Vector3.Dot(meshes[right].position - meshes[left].position, transform.right) < 0f
            : swapColliders;
        if (swapVisuals)
            (meshes[left], meshes[right]) = (meshes[right], meshes[left]);
    }

    private void FitFactoryGeometry()
    {
        Vector3 scale = transform.lossyScale;
        float modelWheelbase = Vector3.Dot(AxleCenter(FrontLeft, FrontRight) - AxleCenter(RearLeft, RearRight), transform.forward);
        // The existing E36 scene rig is a two-times-scale import.
        bool oversized = Mathf.Abs(scale.x - scale.y) < 0.01f && Mathf.Abs(scale.y - scale.z) < 0.01f &&
            modelWheelbase > Defaults.Wheelbase * 1.5f;
        if (oversized)
            transform.localScale *= Defaults.Wheelbase / modelWheelbase;

        Vector3 front = AxleCenter(FrontLeft, FrontRight);
        Vector3 rear = AxleCenter(RearLeft, RearRight);
        for (int i = 0; i < wheels.Length; i++)
        {
            WheelCollider wheel = wheels[i];
            Transform mount = wheel.transform;
            Vector3 center = WheelCenter(i);
            if (oversized)
            {
                Vector3 axle = i < RearLeft ? front : rear;
                float track = i < RearLeft ? Defaults.FrontTrack : Defaults.RearTrack;
                float side = i == FrontLeft || i == RearLeft ? -1f : 1f;
                center += transform.right * (side * track * 0.5f - Vector3.Dot(center - axle, transform.right));
            }
            mount.rotation = transform.rotation;
            Vector3 wheelScale = mount.lossyScale;
            mount.localScale = new Vector3(
                mount.localScale.x / wheelScale.x,
                mount.localScale.y / wheelScale.y,
                mount.localScale.z / wheelScale.z);
            wheel.center = mount.InverseTransformPoint(center);
            wheel.radius = i < RearLeft ? Defaults.FrontTireRadius : Defaults.RearTireRadius;
        }

        // The E36 model has separate rim and tire children under each wheel group.
        if (frontLeftMesh == null && frontRightMesh == null && backLeftMesh == null && backRightMesh == null)
        {
            Transform leftFrontVisual = transform.Find("RF");
            Transform rightFrontVisual = transform.Find("LF");
            Transform leftRearVisual = transform.Find("LB");
            Transform rightRearVisual = transform.Find("RB");
            if (leftFrontVisual != null && rightFrontVisual != null && leftRearVisual != null && rightRearVisual != null)
            {
                meshes[FrontLeft] = leftFrontVisual;
                meshes[FrontRight] = rightFrontVisual;
                meshes[RearLeft] = leftRearVisual;
                meshes[RearRight] = rightRearVisual;
            }
        }
    }

    private bool WheelsAreValid()
    {
        for (int i = 0; i < 4; i++)
        {
            if (wheels[i] == null)
            {
                Debug.LogError("[WhellContoll] A WheelCollider slot is empty. Assign all 4 WheelColliders.", this);
                return false;
            }
            for (int j = i + 1; j < 4; j++)
            {
                if (wheels[i] == wheels[j])
                {
                    Debug.LogError("[WhellContoll] The same WheelCollider is assigned to more than one slot.", this);
                    return false;
                }
            }
        }

        if (GetComponent<Rigidbody>() == null)
        {
            Debug.LogError("[WhellContoll] No Rigidbody found on the car root.", this);
            return false;
        }

        return true;
    }

    private void ApplyCarSetup()
    {
        rb.mass = carMass;
        Vector3 front = AxleCenter(FrontLeft, FrontRight);
        Vector3 rear = AxleCenter(RearLeft, RearRight);
        wheelbase = Mathf.Max(0.1f, Vector3.Dot(front - rear, transform.forward));
        frontTrack = Mathf.Abs(Vector3.Dot(WheelCenter(FrontRight) - WheelCenter(FrontLeft), transform.right));

        Vector3 axle = Vector3.Lerp(rear, front, frontWeightShare);
        float averageRadius = (wheels[FrontLeft].radius + wheels[RearLeft].radius) * 0.5f;
        // The target hub is below the top of the WheelCollider suspension ray.
        float rideExtension = suspensionTravel * 0.45f;
        Vector3 com = axle + transform.up * (centerOfMassHeight - averageRadius - rideExtension);
        // Keep the roof and side protection, but clear the road when the
        // suspension compresses. The original full-height box caught crests.
        if (useFactoryTune && TryGetComponent(out BoxCollider body) && !body.isTrigger)
        {
            Vector3 size = body.size;
            Vector3 center = body.center;
            float floor = transform.InverseTransformPoint(axle - transform.up *
                (averageRadius + rideExtension - 0.24f)).y;
            float trim = Mathf.Clamp(floor - (center.y - size.y * 0.5f), 0f, size.y * 0.2f);
            size.y -= trim;
            center.y += trim * 0.5f;
            body.size = size;
            body.center = center;
        }
        rb.centerOfMass = transform.InverseTransformPoint(com);

        for (int i = 0; i < wheels.Length; i++)
        {
            bool frontWheel = i < RearLeft;
            WheelCollider wheel = wheels[i];
            float supportedMass = carMass * (frontWheel ? frontWeightShare : 1f - frontWeightShare) * 0.5f;
            staticLoad[i] = supportedMass * Physics.gravity.magnitude;
            wheel.sprungMass = supportedMass;
            // Extra rebound travel lets the tires follow dips. Keep spring preload
            // and the static hub position unchanged so the car sits at the same height.
            float travel = suspensionTravel + (useFactoryTune ? 0.075f : 0f);
            wheel.suspensionDistance = travel;
            float spring = useFactoryTune
                ? (frontWheel ? 27000f : 29250f)
                : (frontWheel ? 36000f : 39000f);
            wheel.suspensionSpring = new JointSpring
            {
                spring = spring,
                damper = (useFactoryTune ? 0.8f : 0.9f) * Mathf.Sqrt(spring * supportedMass),
                targetPosition = 1f - 0.68f * suspensionTravel / travel
            };
            // Apply tire forces below the center of mass so braking and lift-off
            // load the front axle and drive torque loads the rear through the springs.
            wheel.forceAppPointDistance = frontWheel ? 0.14f : 0.20f;
            wheel.forwardFriction = MakeCurve(0.20f, 1f, 0.65f, 0.84f, gripForward);
            // The wider rear tires build side force earlier and break away over
            // a longer slip range. Keep custom rigs on their own friction curves.
            bool rearRallyTire = useFactoryTune && !frontWheel;
            wheel.sidewaysFriction = MakeCurve(rearRallyTire ? Defaults.RearPeakSlip : sidewaysPeakSlip, 1f,
                rearRallyTire ? Defaults.RearSlideSlip : sidewaysSlideSlip, sidewaysSlideGrip, frontWheel ? gripFront : gripRear);
        }
    }

    private static WheelFrictionCurve MakeCurve(float extSlip, float extValue, float asySlip, float asyValue, float stiffness)
    {
        return new WheelFrictionCurve
        {
            extremumSlip = extSlip,
            extremumValue = extValue,
            asymptoteSlip = asySlip,
            asymptoteValue = asyValue,
            stiffness = stiffness
        };
    }

    // Remembers each mesh's rotation and visual center, so the wheel
    // lines up with its collider even if the model's pivot is off to the side.
    private void CacheMeshOffsets()
    {
        meshOffset = new Quaternion[4];
        meshCenterOffset = new Vector3[4];

        for (int i = 0; i < 4; i++)
        {
            meshOffset[i] = Quaternion.identity;
            if (meshes[i] == null) continue;

            meshOffset[i] = Quaternion.Inverse(wheels[i].transform.rotation) * meshes[i].rotation;
            if (useAuthoredWheelPivots) continue;

            Renderer[] renderers = meshes[i].GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) continue;

            Bounds bounds = renderers[0].bounds;
            for (int r = 1; r < renderers.Length; r++)
                bounds.Encapsulate(renderers[r].bounds);

            meshCenterOffset[i] = Quaternion.Inverse(meshes[i].rotation) * (bounds.center - meshes[i].position);
        }
    }

    // =====================================================================
    //  INPUT (Update)
    // =====================================================================

    private void OnEnable()
    {
        if (drivingActions == null)
            CreateDrivingActions();

        drivingActions.Enable();
    }


    private void OnDestroy()
    {
        Physics.ContactModifyEvent -= ModifyRailContacts;
        Physics.ContactModifyEventCCD -= ModifyRailContacts;
        if (drivingActions != null)
            drivingActions.Dispose();
    }

    private static float AxisKeys(KeyCode positive, KeyCode altPositive, KeyCode negative, KeyCode altNegative)
    {
        return (Input.GetKey(positive) || Input.GetKey(altPositive) ? 1f : 0f)
             - (Input.GetKey(negative) || Input.GetKey(altNegative) ? 1f : 0f);
    }

    public void SuppressMenuConfirm() => waitForHandbrakeRelease = true;

    private void CreateDrivingActions()
    {
        drivingActions = new InputActionMap("Driving");

        throttleAction = drivingActions.AddAction("Throttle", InputActionType.Value, expectedControlLayout: "Axis");
        throttleAction.AddCompositeBinding("1DAxis")
            .With("Negative", "<Gamepad>/leftTrigger")
            .With("Positive", "<Gamepad>/rightTrigger");

        steeringAction = drivingActions.AddAction("Steering", InputActionType.Value, expectedControlLayout: "Axis");
        steeringAction.AddBinding("<Gamepad>/leftStick/x")
            .WithProcessor("axisDeadzone(min=0.15,max=0.95)");

        handbrakeAction = drivingActions.AddAction("Handbrake", InputActionType.Button);
        handbrakeAction.AddBinding("<Gamepad>/buttonSouth");

        shiftUpAction = drivingActions.AddAction("ShiftUp", InputActionType.Button);
        shiftUpAction.AddBinding("<Gamepad>/rightShoulder");
        shiftDownAction = drivingActions.AddAction("ShiftDown", InputActionType.Button);
        shiftDownAction.AddBinding("<Gamepad>/leftShoulder");

        neutralAction = drivingActions.AddAction("ToggleNeutral", InputActionType.Button);
        neutralAction.AddBinding("<Gamepad>/buttonWest");

        resetAction = drivingActions.AddAction("ResetCar", InputActionType.Button);
        resetAction.AddBinding("<Gamepad>/select");
    }

    [Serializable]
    private class VibrationEffect
    {
        public bool enabled = true;
        [Range(0f, 1f)] public float strength;
        public VibrationEffect(float level) { strength = level; }
        public float Level => enabled ? strength : 0f;
    }

    [Header("Controller Vibration")]
    [SerializeField] private bool vibrationEnabled = true;
    [SerializeField, Range(0f, 1f)] private float vibrationStrength = .65f;
    [SerializeField] private VibrationEffect gravel = new VibrationEffect(.15f);
    [SerializeField] private VibrationEffect gearChanges = new VibrationEffect(.24f);
    [SerializeField] private VibrationEffect jumpLandings = new VibrationEffect(.48f);
    [SerializeField] private VibrationEffect gripLoss = new VibrationEffect(.23f);
    [SerializeField] private VibrationEffect heavyBraking = new VibrationEffect(.25f);
    [SerializeField] private VibrationEffect collisions = new VibrationEffect(.7f);

    private Gamepad rumblePad;
    private float impactEnd, impactPower, landingEnd, landingPower, shiftEnd;
    private float airTime, fallSpeed, nextRumble;
    private bool hadGround, motorsRunning;
    private int gravelWheels;
    private readonly Collider[] lastSurface = new Collider[4];
    private readonly bool[] onGravel = new bool[4];

    // Only the side faces of adjacent rail boxes form the barrier. Exposed
    // ends remain solid. Cache geometry before physics calls us on worker threads.
    private readonly System.Collections.Generic.Dictionary<EntityId, (Vector3 center, Vector3 axis, Vector3 side, bool start, bool end)> railJoints = new();
    private EntityId chassisId;

    private void CacheRailJoints()
    {
        if (!TryGetComponent(out BoxCollider chassis)) return;
        var nearby = new Collider[16];
        foreach (var rail in FindObjectsByType<BoxCollider>(FindObjectsInactive.Exclude))
        {
            if (rail.name != "Guardrail" || rail.attachedRigidbody) continue;
            Transform t = rail.transform;
            Vector3 center = t.TransformPoint(rail.center);
            Vector3 half = t.TransformVector(Vector3.forward * (rail.size.z * .5f));
            bool Joined(Vector3 point)
            {
                int count = Physics.OverlapSphereNonAlloc(point, .18f, nearby, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; ++i)
                {
                    if (nearby[i] is BoxCollider other && other != rail && other.name == "Guardrail" &&
                        Mathf.Abs(Vector3.Dot(t.forward, other.transform.forward)) > .9f)
                        return true;
                }
                return false;
            }
            bool start = Joined(center - half), end = Joined(center + half);
            railJoints.Add(rail.GetEntityId(), (center, t.forward, t.right, start, end));
        }
        if (railJoints.Count == 0) return;
        chassisId = chassis.GetEntityId();
        chassis.hasModifiableContacts = true;
        Physics.ContactModifyEvent += ModifyRailContacts;
        Physics.ContactModifyEventCCD += ModifyRailContacts;
    }

    private void ModifyRailContacts(PhysicsScene scene, Unity.Collections.NativeArray<ModifiableContactPair> pairs)
    {
        foreach (var pair in pairs)
        {
            if (pair.colliderEntityId != chassisId && pair.otherColliderEntityId != chassisId) continue;
            var id = pair.colliderEntityId == chassisId ? pair.otherColliderEntityId : pair.colliderEntityId;
            if (!railJoints.TryGetValue(id, out var rail)) continue;
            for (int i = 0; i < pair.contactCount; ++i)
            {
                Vector3 normal = pair.GetNormal(i);
                if (Mathf.Abs(Vector3.Dot(normal, rail.side)) >= .95f)
                {
                    // PhysX scales sliding friction with the normal impulse at each
                    // contact, so pressing harder into the barrier costs more speed.
                    pair.SetStaticFriction(i, .30f);
                    pair.SetDynamicFriction(i, .25f);
                    continue;
                }
                if (Mathf.Abs(Vector3.Dot(normal, rail.axis)) < .85f) continue;
                bool atStart = Vector3.Dot(pair.GetPoint(i) - rail.center, rail.axis) < 0f;
                if (atStart ? rail.start : rail.end) pair.IgnoreContact(i);
            }
        }
    }

    // A scrape should settle parallel to the rail. A rear-corner strike can
    // otherwise yaw the nose back into the barrier just as the rail ends.
    private void GlideAlongRail(Collision hit, Vector3 normal, float closing)
    {
        if (hit.rigidbody != null || hit.collider.name != "Guardrail") return;
        Vector3 away = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;
        if (Mathf.Abs(Vector3.Dot(away, hit.transform.right)) < .95f) return;

        Vector3 along = Vector3.Cross(Vector3.up, away);
        Vector3 v = Velocity;
        float speed = Vector3.Dot(v, along);
        if (Mathf.Abs(speed) < 6f || closing > Mathf.Abs(speed) * .4f) return;
        along *= Mathf.Sign(speed);
        if (Vector3.Dot(transform.forward, along) < .9f) return;

        // Redirect existing horizontal momentum without adding speed.
        float lateral = Vector3.Dot(v, away);
        float release = Mathf.Min(.65f, closing * .12f);
        if (lateral < release)
        {
            float tangent = Mathf.Sqrt(speed * speed - release * release);
            rb.linearVelocity = along * tangent + away * release + Vector3.up * v.y;
        }

        Vector3 spin = rb.angularVelocity;
        float turn = Vector3.Cross(along, away).y;
        float inward = -Vector3.Dot(transform.forward, away);
        float alignmentRate = Mathf.Clamp(inward * 7.5f + .1f, 0f, 2f);
        spin.y = turn * Mathf.Clamp(spin.y * turn, alignmentRate, alignmentRate + .12f);
        rb.angularVelocity = spin;
    }

    private void OnCollisionEnter(Collision hit)
    {
        if (!isActiveAndEnabled || Time.timeScale == 0f) return;
        float speed = 0f;
        Vector3 wall = Vector3.zero;
        for (int i = 0; i < hit.contactCount; i++)
        {
            Vector3 normal = hit.GetContact(i).normal;
            float closing = Mathf.Abs(Vector3.Dot(hit.relativeVelocity, normal));
            if (Mathf.Abs(normal.y) >= .65f || closing <= speed) continue;
            speed = closing;
            wall = normal;
        }
        if (speed < 1.4f) return;
        if (g36Visuals) g36Visuals.Dent(hit, wall, speed);

        // Limit rebound and spin after a hard impact.
        if (speed > 3f && hit.rigidbody == null)
        {
            Vector3 away = Vector3.ProjectOnPlane(wall, Vector3.up).normalized;
            Vector3 velocity = Velocity;
            float rebound = Vector3.Dot(velocity, away);
            float limit = Mathf.Min(2f, speed * .12f);
            if (rebound > limit) velocity -= away * (rebound - limit);
            velocity.y = Mathf.Min(velocity.y, Mathf.Max(0f, preImpactVerticalSpeed) + 1.25f);
            rb.linearVelocity = velocity;
            Vector3 spin = rb.angularVelocity;
            spin.y = Mathf.Clamp(spin.y, -2.7f, 2.7f);
            rb.angularVelocity = Vector3.ClampMagnitude(spin, 3.2f);
        }

        GlideAlongRail(hit, wall, speed);

        if (!vibrationEnabled || Gamepad.current == null || collisions.Level <= 0f || !Application.isFocused) return;
        float severity = Mathf.InverseLerp(1.4f, 16f, speed);
        float power = Mathf.Lerp(.22f, 1f, severity);
        if (Time.unscaledTime < impactEnd && power <= impactPower) return;
        impactPower = power;
        impactEnd = Time.unscaledTime + Mathf.Lerp(.09f, .29f, severity);
    }

    private void TrackLanding(float dt)
    {
        if (groundedCount == 0)
        {
            if (hadGround)
            {
                airTime += dt;
                fallSpeed = Mathf.Max(fallSpeed, -Velocity.y);
            }
            return;
        }
        if (airTime > .12f && fallSpeed > 1.5f && jumpLandings.enabled)
        {
            landingPower = Mathf.Lerp(.25f, 1f, Mathf.InverseLerp(1.5f, 8f, fallSpeed));
            landingEnd = Time.unscaledTime + .19f;
        }
        hadGround = true;
        airTime = fallSpeed = 0f;
    }

    private void UpdateVibration()
    {
        Gamepad pad = Gamepad.current;
        if (rumblePad != null && rumblePad != pad) StopVibration();
        if (!vibrationEnabled || vibrationStrength <= 0f || pad == null ||
            !Application.isFocused || Time.timeScale == 0f)
        {
            StopVibration();
            return;
        }
        float now = Time.unscaledTime;
        if (now < nextRumble) return;
        nextRumble = now + .025f;

        float impact = now < impactEnd ? collisions.Level * impactPower : 0f;
        float landing = jumpLandings.Level * landingPower * Mathf.Clamp01((landingEnd - now) / .16f);
        float shift = now < shiftEnd ? gearChanges.Level : 0f;
        float low = Mathf.Max(impact, Mathf.Max(landing, shift));
        float high = Mathf.Max(impact * .72f, shift * .55f);
        if (groundedCount > 0 && speedMS > 2f)
        {
            float moving = Mathf.InverseLerp(2f, 9f, speedMS);
            float texture = gravel.Level * (gravelWheels * .25f) * moving;
            if (texture > 0f)
                high = Mathf.Max(high, texture * (.35f + .65f * Mathf.PerlinNoise(DistanceMeters * 1.3f, .7f)));
            float sliding = Mathf.Max(squealVolume, Mathf.InverseLerp(7f, 22f, AbsSlipAngle));
            low = Mathf.Max(low, gripLoss.Level * moving * sliding);
            if (brakePedal > .68f && Mathf.Repeat(now, .125f) < .065f)
                high = Mathf.Max(high, heavyBraking.Level * moving * Mathf.InverseLerp(.68f, 1f, brakePedal));
        }

        // Mix by peak rather than summing overlapping effects.
        bool active = Mathf.Max(low, high) * vibrationStrength > .01f;
        if (active || motorsRunning)
        {
            rumblePad = pad;
            pad.SetMotorSpeeds(active ? low * vibrationStrength : 0f, active ? high * vibrationStrength : 0f);
            motorsRunning = active;
        }
    }

    private void StopVibration()
    {
        if (motorsRunning && rumblePad != null && rumblePad.added) rumblePad.SetMotorSpeeds(0f, 0f);
        rumblePad = null;
        motorsRunning = hadGround = false;
        impactEnd = landingEnd = shiftEnd = airTime = fallSpeed = nextRumble = 0f;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) StopVibration();
    }

    private void Update()
    {
        UpdateVibration();
        bool cross = handbrakeAction.IsPressed();
        if (!cross) waitForHandbrakeRelease = false;
        if (Time.timeScale == 0f) return;

        // Legacy Horizontal/Vertical also read joystick axes, including left stick Y.
        float keyboardGas = AxisKeys(KeyCode.W, KeyCode.UpArrow, KeyCode.S, KeyCode.DownArrow);
        float keyboardSteer = AxisKeys(KeyCode.D, KeyCode.RightArrow, KeyCode.A, KeyCode.LeftArrow);
        float pedal = throttleAction.ReadValue<float>();
        float turn = steeringAction.ReadValue<float>();
        throttleInput = Mathf.Abs(pedal) > 0.01f ? pedal : keyboardGas;
        steerInput = Mathf.Abs(turn) > 0.01f ? turn : keyboardSteer;
        handbrakeHeld = Input.GetKey(handbrakeKey) || (cross && !waitForHandbrakeRelease);

        if (Input.GetKeyDown(shiftUpKey) || shiftUpAction.WasPressedThisFrame()) queuedShift = 1;
        if (Input.GetKeyDown(shiftDownKey) || shiftDownAction.WasPressedThisFrame()) queuedShift = -1;
        if (Input.GetKeyDown(neutralKey) || neutralAction.WasPressedThisFrame()) neutralRequested = true;
        if (Input.GetKeyDown(resetKey) || resetAction.WasPressedThisFrame()) ResetUpright();
        if (Input.GetKeyDown(debugToggleKey)) showDebug = !showDebug;
    }

    // =====================================================================
    //  PHYSICS (FixedUpdate)
    // =====================================================================

    private float preImpactVerticalSpeed;

    private void FixedUpdate()
    {
        preImpactVerticalSpeed = Velocity.y;
        float dt = Time.fixedDeltaTime;

        UpdateMotion();
        DistanceMeters += speedMS * dt;
        UpdateDriftState(dt);           // IsDrifting, duration, events
        UpdateWheelSlip(dt);            // per-wheel slip + load, events, squeal
        TrackLanding(dt);
        ApplyThrottleAndBrakes(dt);
        ApplySteering(dt);              // smoothed, speed-sensitive steering + counter-steer
        UpdateFrontGrip(dt);            // tire grip from load + combined slip
        UpdateRearGrip(dt);
        ApplyResistanceAndStability();
        DampenGrowingSlide();
    }

    // --- slip angle -------------------------------------------------------
    private void UpdateMotion()
    {
        Vector3 vel = Velocity;
        Vector3 up = transform.up;
        Vector3 flat = Vector3.ProjectOnPlane(vel, up);

        speedMS = flat.magnitude;
        forwardSpeedMS = Vector3.Dot(vel, transform.forward);

        // A reversing car turns about its rearward travel axis. Measuring from
        // the nose incorrectly turns a normal parking manoeuvre into a drift.
        Vector3 heading = InReverse && forwardSpeedMS < 0f ? -transform.forward : transform.forward;
        float raw = speedMS > 0.01f ? Vector3.SignedAngle(heading, flat, up) : 0f;
        // Preserve the forward-gear recovery assist for a spin past 90 degrees.
        if (!InReverse && forwardSpeedMS < -1f)
            raw *= 1f - Mathf.InverseLerp(135f, 165f, Mathf.Abs(raw));
        slipAngle = raw * Mathf.InverseLerp(SlipMinSpeed, SlipMinSpeed * 2f, speedMS);
    }

    // --- drift state ------------------------------------------------------
    private void UpdateDriftState(float dt)
    {
        if (InReverse)
        {
            EndDrift();
            return;
        }

        float kmh = SpeedKmh;
        float absSlip = Mathf.Abs(slipAngle);

        bool canEnter = absSlip >= driftEnterAngle && kmh >= driftMinSpeedKmh;
        bool canStay = absSlip >= driftExitAngle && kmh >= driftMinSpeedKmh * 0.6f;

        if (!isDrifting)
        {
            if (canEnter)
            {
                isDrifting = true;
                driftTimer = 0f;
                driftExitTimer = 0f;
                OnDriftStarted?.Invoke();
            }
            return;
        }

        if (canStay)
        {
            driftExitTimer = 0f;
            driftTimer += dt;
        }
        else
        {
            driftExitTimer += dt;
            if (driftExitTimer >= driftExitDelay) EndDrift();
        }
    }

    private void EndDrift()
    {
        if (!isDrifting) return;
        isDrifting = false;
        lastDriftDuration = driftTimer;
        driftTimer = 0f;
        driftExitTimer = 0f;
        OnDriftEnded?.Invoke(lastDriftDuration);
    }

    // --- per-wheel slip for effects ----------------------------------------
    private void UpdateWheelSlip(float dt)
    {
        float maxSlip = 0f;
        gravelWheels = 0;
        groundedCount = 0;   // used so rolling resistance stops when airborne

        for (int i = 0; i < 4; i++)
        {
            WheelSlipData d = default;

            if (wheels[i].GetGroundHit(out WheelHit hit))
            {
                // Only inspect surface names when the wheel changes collider.
                if (hit.collider != lastSurface[i])
                {
                    lastSurface[i] = hit.collider;
                    onGravel[i] = hit.collider != null &&
                        hit.collider.name.IndexOf("gravel", StringComparison.OrdinalIgnoreCase) >= 0;
                }
                if (onGravel[i]) gravelWheels++;
                d.grounded = true;
                groundedCount++;
                d.forwardSlip = hit.forwardSlip;
                d.sidewaysSlip = hit.sidewaysSlip;
                d.load = hit.force;   // vertical tire load, drives the weight-transfer grip model

                float magnitude = Mathf.Sqrt(hit.forwardSlip * hit.forwardSlip + hit.sidewaysSlip * hit.sidewaysSlip);
                d.slip01 = Mathf.InverseLerp(skidSlipThreshold, skidFullSlip, magnitude);
                d.point = hit.point;
                d.normal = hit.normal;

                maxSlip = Mathf.Max(maxSlip, d.slip01);
            }

            slipData[i] = d;
            OnWheelSlip?.Invoke(i, d);
        }

        // Squeal follows the worst wheel; silent when (almost) parked.
        float movingGate = Mathf.InverseLerp(0.5f, 3f, speedMS);
        float smoothing = 1f - Mathf.Exp(-squealSmoothing * dt);
        squealVolume = Mathf.Lerp(squealVolume, maxSlip * movingGate, smoothing);
    }

    private void ApplyThrottleAndBrakes(float dt)
    {
        bool upright = transform.up.y > FlippedUpThreshold;
        UpdateDriveDirection(dt);

        float demand = reverseSelected ? -throttleInput : throttleInput;
        if (Gear == 0 && !IsShifting && Mathf.Abs(demand) <= 0.12f) demand = 0f;
        bool holdingReverse = reverseSelected && (handbrakeHeld || handbrakePedal > 0.1f);
        float throttleTarget = upright && !holdingReverse ? Mathf.Max(0f, demand) : 0f;
        float brakeTarget = Mathf.Max(0f, -demand);
        float handbrakeTarget = handbrakeHeld ? 1f : 0f;
        appliedThrottle = Mathf.MoveTowards(appliedThrottle, throttleTarget,
            (throttleTarget > appliedThrottle ? throttleRiseRate : throttleFallRate) * dt);
        brakePedal = Mathf.MoveTowards(brakePedal, brakeTarget,
            (brakeTarget > brakePedal ? brakeRiseRate : brakeFallRate) * dt);
        handbrakePedal = Mathf.MoveTowards(handbrakePedal, handbrakeTarget,
            (handbrakeTarget > handbrakePedal ? handbrakeRiseRate : handbrakeFallRate) * dt);

        // The tire may still touch the road while carrying almost no load.
        // Cut power as the axle unloads and feed it back in over the landing.
        float rearLoad = Mathf.Max(0f, slipData[RearLeft].load) + Mathf.Max(0f, slipData[RearRight].load);
        float supported = Mathf.InverseLerp(0.10f, 0.68f, rearLoad / (staticLoad[RearLeft] + staticLoad[RearRight]));
        driveSupport = Mathf.Min(supported, driveSupport + 8f * dt);

        // A free-revving engine says nothing about road speed. Wait for steady
        // contact after a jump or handbrake release before selecting a gear.
        bool driving = upright && driveSupport > 0.5f && !handbrakeHeld && handbrakePedal < 0.1f &&
            slipData[RearLeft].grounded && slipData[RearRight].grounded;
        driveContactTime = driving ? Mathf.Min(1f, driveContactTime + dt) : 0f;
        UpdateGearbox(dt);
        ApplyDriveTorque(UpdateDrivetrain(dt, upright), upright);

        float hold = speedMS < 0.6f && throttleTarget < 0.05f && brakePedal < 0.05f
            ? CoastBrake * (1f - speedMS / 0.6f) : 0f;
        if (upright && groundedCount >= 2 && (InReverse || speedMS <= 0.5f))
            hold = Mathf.Max(hold, LowSpeedBrakeAssist());

        for (int i = 0; i < wheels.Length; i++)
        {
            bool rear = i >= RearLeft;
            float service = brakePedal * brakeTorque * (rear ? rearBrakeShare : 1f);
            // Service ABS can release individual wheels. The mechanical handbrake bypasses it.
            bool locking = antiLockBrakes && service > 0f && speedMS > 3f &&
                slipData[i].grounded && Mathf.Abs(slipData[i].forwardSlip) > 0.25f;
            absPressure[i] = Mathf.MoveTowards(absPressure[i], locking ? 0.15f : 1f,
                (locking ? 12f : 5f) * dt);
            wheels[i].brakeTorque = service * absPressure[i] + (rear ? handbrakePedal * handbrakePower : 0f) + hold;
        }
    }

    // Per-wheel brake torque, using the road grade rather than body pitch
    // so suspension dive does not trigger hill hold.
    private float LowSpeedBrakeAssist()
    {
        if (speedMS > 0.5f && SpeedKmh < reverseSpeedKmh - 1f) return 0f;
        Vector3 normal = Vector3.zero;
        for (int i = 0; i < wheels.Length; i++)
            if (slipData[i].grounded) normal += slipData[i].normal;

        Vector3 alongRoad = Vector3.ProjectOnPlane(transform.forward, normal).normalized;
        float downhill = Vector3.Dot(Physics.gravity, alongRoad);
        float radius = (wheels[RearLeft].radius + wheels[RearRight].radius) * 0.5f;
        float torquePerAcceleration = rb.mass * radius / groundedCount;
        if (speedMS <= 0.5f)
        {
            // Hold both directions in neutral. As the clutch bites, only
            // oppose rollback, allowing the selected gear to pull away.
            bool holding = Gear == 0 || IsShifting || appliedThrottle < 0.05f;
            // WheelCollider can creep downhill with the brakes locked.
            // Assist static friction only as manual neutral settles to rest.
            if (manualNeutral && groundedCount == 4 && Mathf.Abs(downhill) > 0.1f)
            {
                float holdFraction = Mathf.InverseLerp(0.5f, 0.25f, speedMS);
                rb.AddForce(-alongRoad * (downhill * holdFraction), ForceMode.Acceleration);
            }
            float direction = Gear < 0 ? -1f : 1f;
            float grade = holding ? Mathf.Abs(downhill) : -direction * downhill;
            if (grade < 0.1f) return 0f;
            float axleTorque = wheels[RearLeft].motorTorque + wheels[RearRight].motorTorque;
            float drive = holding ? 0f : Mathf.Max(0f, direction * axleTorque);
            return Mathf.Max(0f, grade * torquePerAcceleration * 1.15f - drive / groundedCount);
        }

        // A throttle cut alone cannot limit speed when gravity drives the car.
        if (forwardSpeedMS >= 0f || Gear >= 0) return 0f;
        float approach = Mathf.InverseLerp(reverseSpeedKmh - 1f, reverseSpeedKmh, SpeedKmh);
        float excess = Mathf.Max(0f, SpeedKmh - reverseSpeedKmh);
        return torquePerAcceleration * Mathf.Min(5f, approach * Mathf.Max(0f, -downhill) + excess);
    }

    private void EnterNeutral(bool manual)
    {
        manualNeutral = manual;
        reverseSelected = reengagingAfterUpshift = false;
        Gear = selectedGear = queuedShift = 0;
        shiftTimeRemaining = shiftCooldown = manualShiftHold = downshiftDelay = 0f;
        stoppedIdleTime = reverseHoldTime = clutchEngagement = launchWheelTorque = 0f;
    }

    private int RollingGear()
    {
        float roadRpm = Mathf.Abs(forwardSpeedMS) / (wheels[RearLeft].radius * RpmToRad);
        float wheelRpm = Mathf.Max(roadRpm, Mathf.Max(Mathf.Abs(filteredWheelRpm), Mathf.Abs(DrivenWheelRpm())));
        int gear = 1;
        // Use the calibrated road-speed bands too. A coasting tire turns
        // more slowly than a driven tire at the same speed.
        while (gear < ForwardRatios.Length &&
               (ForwardSpeedKmh >= DownshiftKmh[gear - 1] * 0.94f ||
                wheelRpm * OverallRatio(gear) > AutomaticUpshiftRpm - 150f))
            gear++;
        return gear;
    }

    private void UpdateDriveDirection(float dt)
    {
        // Arm reverse while the handbrake holds the car. The clutch remains
        // open until release. Never queue a direction change at driving speed.
        bool stopped = speedMS < 0.3f && groundedCount >= 2 && transform.up.y > FlippedUpThreshold;
        // Unlike automatic neutral, manually selected N stays disconnected
        // even with the throttle held. Never change direction while rolling.
        bool toggle = neutralRequested;
        neutralRequested = false;
        if (toggle && !manualNeutral)
        {
            EnterNeutral(true);
            return;
        }
        if (manualNeutral)
        {
            bool requestDrive = toggle || (queuedShift > 0 && forwardSpeedMS >= -0.3f);
            bool requestReverse = (queuedShift < 0 && stopped) || (toggle && forwardSpeedMS < -0.3f);
            queuedShift = 0;
            if ((!requestDrive && !requestReverse) || groundedCount < 2 ||
                transform.up.y <= FlippedUpThreshold || (!stopped && Mathf.Abs(forwardSpeedMS) < 0.3f))
                return;
            if (requestReverse && -ForwardSpeedKmh > reverseSpeedKmh + 1f)
                return;
            manualNeutral = false;
            reverseSelected = requestReverse;
            BeginShift(requestReverse ? -1 : RollingGear());
            manualShiftHold = stopped ? 2f : 0f;
            return;
        }

        // A brief pause while braking or changing pedals must not shift the car.
        // Leave an explicit Q/E selection engaged long enough to pull away.
        bool idle = stopped && speedMS < 0.1f && Mathf.Abs(throttleInput) < 0.05f &&
            queuedShift == 0 && !IsShifting && Gear != 0 && manualShiftHold <= 0f;
        stoppedIdleTime = idle ? stoppedIdleTime + dt : 0f;
        if (stoppedIdleTime >= NeutralDelay)
        {
            EnterNeutral(false);
            appliedThrottle = 0f;
        }

        // First is ready for take-off. Keep the existing clutch ramp on W.
        if (Gear == 0 && !IsShifting && throttleInput > 0.12f && forwardSpeedMS > -0.3f &&
            groundedCount >= 2 && transform.up.y > FlippedUpThreshold)
        {
            Gear = selectedGear = 1;
            queuedShift = 0;
            reverseHoldTime = 0f;
        }

        bool selectReverse = stopped && (Gear == 0 || Gear == 1) && queuedShift < 0 && throttleInput <= 0.12f;
        bool selectFirst = stopped && Gear <= 0 && queuedShift > 0 && throttleInput >= -0.12f;
        reverseHoldTime = stopped && !reverseSelected && throttleInput < -0.12f
            ? reverseHoldTime + dt : 0f;
        bool wantsReverse = !reverseSelected && (selectReverse || reverseHoldTime + 0.0001f >= ReverseIntentSeconds);
        bool wantsForward = selectFirst || (reverseSelected && stopped && throttleInput > 0.12f);
        if (wantsReverse || wantsForward)
        {
            reverseSelected = wantsReverse;
            reverseHoldTime = 0f;
            appliedThrottle = 0f;
            BeginShift(reverseSelected ? -1 : 1);
            manualShiftHold = selectReverse || selectFirst ? 2f : 0f;
            queuedShift = 0;
        }
    }

    private static float OverallRatio(int gear)
    {
        if (gear == 0) return 0f;
        if (gear < 0)
            return -ReverseRatio * FinalDrive;

        return ForwardRatios[gear - 1] * FinalDrive;
    }

    private float DrivenWheelRpm() => (wheels[RearLeft].rpm + wheels[RearRight].rpm) * 0.5f;

    private void BeginShift(int gear)
    {
        reengagingAfterUpshift = Gear > 0 && gear > Gear;
        selectedGear = gear;
        // Start clutch take-up during the last quarter of the upshift to preserve acceleration.
        shiftTimeRemaining = ShiftInterval;
        clutchEngagement = 0f;
    }

    private void UpdateGearbox(float dt)
    {
        downshiftDelay = Mathf.Max(0f, downshiftDelay - dt);
        shiftCooldown = Mathf.Max(0f, shiftCooldown - dt);
        manualShiftHold = Mathf.Max(0f, manualShiftHold - dt);
        if (IsShifting)
        {
            // Do not complete an automatic upshift that was interrupted mid-change.
            if (reengagingAfterUpshift && manualShiftHold <= 0f && driveContactTime == 0f)
            {
                selectedGear = Gear;
                shiftTimeRemaining = 0f;
                reengagingAfterUpshift = false;
                return;
            }
            shiftTimeRemaining = Mathf.Max(0f, shiftTimeRemaining - dt);
            if (!IsShifting)
            {
                // Only delay the opposite automatic shift. Manual requests
                // and another full-throttle upshift stay responsive.
                downshiftDelay = selectedGear > Gear && Gear > 0 ? 0.85f : 0f;
                if (Gear != selectedGear && selectedGear != 0 && gearChanges.enabled)
                    shiftEnd = Time.unscaledTime + .085f;
                Gear = selectedGear;
                shiftCooldown = 0.22f;
            }
            return;
        }

        int shift = queuedShift;
        queuedShift = 0;
        if (reverseSelected || Gear < 1)
            return;

        // Prevent downshifts that would over-rev even if the driven wheels are sliding.
        float roadWheelRpm = Mathf.Abs(forwardSpeedMS) / (wheels[RearLeft].radius * RpmToRad);
        float wheelRpm = Mathf.Abs(DrivenWheelRpm());
        float safeWheelRpm = Mathf.Max(roadWheelRpm, wheelRpm);
        if (shift != 0)
        {
            int requested = Mathf.Clamp(Gear + shift, 1, ForwardRatios.Length);
            if (requested != Gear && (shift > 0 || safeWheelRpm * OverallRatio(requested) < EngineLimitRpm - 180f))
            {
                BeginShift(requested);
                manualShiftHold = 2f;
            }
            return;
        }

        if (!AutoShiftReady)
            return;

        // Hold the gear through a handbrake turn. Once stopped with the rear
        // wheels planted, select first before the driver releases the brake.
        bool stoppedOnHandbrake = handbrakeHeld && speedMS < 0.3f &&
            slipData[RearLeft].grounded && slipData[RearRight].grounded &&
            transform.up.y > FlippedUpThreshold;
        if (driveContactTime < 0.1f && !stoppedOnHandbrake)
            return;

        float roadKmh = Mathf.Max(0f, ForwardSpeedKmh);
        // Separate up and down thresholds so a small change in speed cannot hunt
        // between gears. After heavy braking, select the lower gear in one shift.
        float stableWheelRpm = Mathf.Max(roadWheelRpm, Mathf.Abs(filteredWheelRpm));
        if (Gear > 1 && downshiftDelay > 0f && roadKmh > DownshiftKmh[Gear - 2] * 0.55f)
            return;

        int lower = Gear;
        while (lower > 1 && roadKmh <= DownshiftKmh[lower - 2] * 0.94f &&
               stableWheelRpm * OverallRatio(lower - 1) < EngineLimitRpm - 180f)
            lower--;
        if (lower != Gear)
            BeginShift(lower);
    }

    // Integrate crank inertia, then transfer torque through a finite-capacity slipping clutch.
    private float UpdateDrivetrain(float dt, bool upright)
    {
        float ratio = OverallRatio(Gear);
        // WheelCollider reports the last physics step's wheel speeds. Compliance in
        // the driveline keeps that feedback from alternating between drive and braking.
        float axleRpm = DrivenWheelRpm();
        if (driveSupport < 1f && Gear != 0 && !handbrakeHeld)
        {
            // A spinning, unloaded tire is a poor speed reference for the clutch.
            float roadRpm = forwardSpeedMS / (wheels[RearLeft].radius * RpmToRad);
            axleRpm = Mathf.Lerp(roadRpm, axleRpm, driveSupport);
        }
        filteredWheelRpm = Mathf.Lerp(filteredWheelRpm, axleRpm, 1f - Mathf.Exp(-dt / 0.10f));
        float shaftOmega = filteredWheelRpm * RpmToRad * ratio;
        float rpm = EngineRpm;
        if (rpm >= EngineLimitRpm - 0.5f)
            limiterActive = true;
        else if (rpm <= EngineLimitRpm - 110f)
            limiterActive = false;

        float throttle = 0f;
        if (upright && !limiterActive)
        {
            if (IsShifting)
                throttle = DownshiftBlip(rpm);
            else
            {
                float reverseCut = Gear < 0
                    ? Mathf.InverseLerp(reverseSpeedKmh, reverseSpeedKmh - 4f, SpeedKmh)
                    : 1f;
                throttle = appliedThrottle * reverseCut;
                if (Gear == ForwardRatios.Length)
                    throttle *= Mathf.InverseLerp(RallyTopSpeedKmh + 0.7f, RallyTopSpeedKmh - 0.6f, ForwardSpeedKmh);
                if (Gear != 0 && !handbrakeHeld)
                    throttle *= driveSupport;
                // Restore power as the clutch bites so the unloaded engine cannot flare.
                if (reengagingAfterUpshift)
                    throttle *= clutchEngagement;
            }
        }

        // Closed-throttle pumping loss rises with engine speed. The idle valve
        // supplies just enough torque to offset it around the warm idle target.
        float pumpingLoss = 11f + 0.007f * rpm + 0.00000055f * rpm * rpm;
        float idleLoss = 11f + 0.007f * EngineIdleRpm + 0.00000055f * EngineIdleRpm * EngineIdleRpm;
        float idleTorque = Mathf.Clamp(idleLoss + (EngineIdleRpm - rpm) * 0.42f, 0f, 85f);
        float coastTorque = (idleTorque - pumpingLoss) * (1f - throttle);
        float fullLoadTorque = engineTorqueCurve.Evaluate(rpm);
        float firingTorque = fullLoadTorque * throttle;
        // Match the longer gearbox's high-speed pull, tapering the trim out before the shift.
        if (Gear >= 5)
        {
            float torqueScale = Gear == 5 ? 0.91f : 0.98f;
            firingTorque *= Mathf.Lerp(torqueScale, 1f, Mathf.InverseLerp(6700f, 7100f, rpm));
        }
        float availableTorque = (EngineLimitRpm * RpmToRad - engineOmega) * EngineInertia / dt - coastTorque;
        // Fuel cut limits combustion. The wheels can still back-drive the crank.
        firingTorque = Mathf.Min(firingTorque, Mathf.Max(0f, availableTorque));
        EngineThrottle = fullLoadTorque > 0f ? firingTorque / fullLoadTorque : 0f;
        EngineTorqueNm = coastTorque + firingTorque;
        float freeOmega = engineOmega + EngineTorqueNm * dt / EngineInertia;

        bool brakingToStop = brakePedal > 0.08f && shaftOmega < 1250f * RpmToRad;
        bool clutchOpen = Gear == 0 || IsShifting || !upright || handbrakeHeld || handbrakePedal > 0.1f ||
            RearAxleUnloaded || driveSupport <= 0.01f || brakingToStop ||
            (shaftOmega < EngineIdleRpm * RpmToRad && appliedThrottle < 0.04f);
        float clutchTorque = 0f;
        if (clutchOpen)
            clutchEngagement = 0f;
        else
        {
            // Feed in the clutch progressively as the crank picks up and the input shaft turns.
            // Near idle it can slip under load; once moving, the wheels can back-drive the crank.
            float crankTakeup = Mathf.InverseLerp(EngineIdleRpm - 120f, EngineIdleRpm + 2400f, rpm);
            float shaftTakeup = Mathf.InverseLerp(EngineIdleRpm * RpmToRad, 2200f * RpmToRad, shaftOmega);
            float pressure = Mathf.Lerp(crankTakeup, 1f, shaftTakeup);
            clutchEngagement = Mathf.MoveTowards(clutchEngagement, pressure, 7f * dt);
            float capacity = ClutchCapacity * clutchEngagement;
            float speedDifference = freeOmega - shaftOmega;
            clutchTorque = Mathf.Clamp(speedDifference / (dt / EngineInertia + 1f / ClutchStiffness),
                -capacity, capacity);
        }

        engineOmega = Mathf.Clamp(freeOmega - clutchTorque * dt / EngineInertia,
            EngineIdleRpm * 0.6f * RpmToRad, EngineLimitRpm * RpmToRad);

        if (!IsShifting && (clutchEngagement >= 1f || clutchOpen || shiftCooldown <= 0f))
            reengagingAfterUpshift = false;

        // Shift on the 7200 RPM crossing only above the next gear's downshift
        // speed. Free revs or wheelspin at low road speed must not trigger it.
        if (AutoShiftReady && driveContactTime >= 0.1f && !IsShifting &&
            brakePedal < 0.05f && throttleInput > 0.05f &&
            Gear < ForwardRatios.Length && clutchEngagement >= 0.7f &&
            ForwardSpeedKmh >= DownshiftKmh[Gear - 1] + 1f &&
            engineOmega >= AutomaticUpshiftRpm * RpmToRad)
        {
            engineOmega = AutomaticUpshiftRpm * RpmToRad;
            BeginShift(Gear + 1);
        }
        clutchTravel = 1f - clutchEngagement;

        float wheelTorque = clutchTorque * ratio * drivetrainEfficiency;
        if (Gear == 1 && appliedThrottle > 0f && !clutchOpen && !IsShifting)
        {
            // The short first gear amplifies alternating tire slip and grip on launch.
            launchWheelTorque = Mathf.Lerp(launchWheelTorque, wheelTorque, 1f - Mathf.Exp(-dt / 0.04f));
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(30f, 43f, SpeedKmh));
            return Mathf.Lerp(launchWheelTorque, wheelTorque, blend);
        }
        launchWheelTorque = 0f;
        return wheelTorque;
    }

    private float DownshiftBlip(float rpm)
    {
        if (selectedGear <= 0 || (Gear != 0 && selectedGear >= Gear))
            return 0f;

        float roadWheelRpm = Mathf.Max(0f, forwardSpeedMS) / (wheels[RearLeft].radius * RpmToRad);
        float shaftRpm = Mathf.Max(roadWheelRpm, filteredWheelRpm) * OverallRatio(selectedGear);
        float target = Mathf.Clamp(shaftRpm, EngineIdleRpm, EngineLimitRpm - 180f);
        return 0.60f * Mathf.InverseLerp(80f, 1800f, target - rpm);
    }

    private void ApplyDriveTorque(float wheelTorque, bool upright)
    {
        float half = upright ? wheelTorque * 0.5f : 0f;
        float rpmDifference = wheels[RearLeft].rpm - wheels[RearRight].rpm;
        float maxBias = Mathf.Min(Mathf.Abs(half), Mathf.Abs(half) * lsdLock + lsdPreload);
        float bias = Mathf.Clamp(rpmDifference * lsdRamp, -maxBias, maxBias);
        wheels[FrontLeft].motorTorque = 0f;
        wheels[FrontRight].motorTorque = 0f;
        wheels[RearLeft].motorTorque = half - bias;
        wheels[RearRight].motorTorque = half + bias;
    }

    // --- steering -------------------------------------------------------------
    private void ApplySteering(float dt)
    {
        // the input ramps toward the key / stick and returns to center on its own.
        // The return gets stronger with speed (self-centering).
        bool rising = Mathf.Abs(steerInput) > Mathf.Abs(steerSmooth) && steerInput * steerSmooth >= 0f;
        float returnBoost = Mathf.Lerp(1f, SteerReturnSpeedBoost, Mathf.Clamp01(SpeedKmh / Mathf.Max(topSpeedKmh, 1f)));
        // Respond sooner to decisive turn-in without amplifying small stick corrections.
        float cornerDemand = Mathf.InverseLerp(.30f, .85f, Mathf.Abs(steerInput));
        float turnIn = Mathf.InverseLerp(35f, 85f, ForwardSpeedKmh) * cornerDemand;
        float inputRate = rising ? steerRiseRate * (1f + .34f * turnIn) : steerReturnRate * returnBoost;
        steerSmooth = Mathf.MoveTowards(steerSmooth, steerInput, inputRate * dt);

        float speedFactor = Mathf.Lerp(1f, highSpeedSteer,
            Mathf.InverseLerp(steerReduceStartKmh, Mathf.Max(topSpeedKmh, steerReduceStartKmh + 1f), SpeedKmh));
        float roadLimit = Mathf.Atan(23f * wheelbase / Mathf.Max(1f, speedMS * speedMS)) * Mathf.Rad2Deg + 2f;
        // Give the driver more rack travel while steering into a slide.
        if (!InReverse && steerSmooth * slipAngle > 0f)
            roadLimit = Mathf.Lerp(roadLimit, maxSteer, 0.55f * Mathf.InverseLerp(8f, 34f, Mathf.Abs(slipAngle)));
        float target = steerSmooth * Mathf.Min(maxSteer * speedFactor, roadLimit) + CounterSteer();
        target = Mathf.Clamp(target, -maxSteer, maxSteer);

        steerAngle = Mathf.MoveTowards(steerAngle, target, steerSpeed / SteeringRatio * dt);
        float tangent = Mathf.Tan(steerAngle * Mathf.Deg2Rad);
        float trackFactor = frontTrack * 0.4f / wheelbase;
        wheels[FrontLeft].steerAngle = Mathf.Atan(tangent / (1f + tangent * trackFactor)) * Mathf.Rad2Deg;
        wheels[FrontRight].steerAngle = Mathf.Atan(tangent / (1f - tangent * trackFactor)) * Mathf.Rad2Deg;
    }

    // Turns the front wheels toward the direction of travel.
    // The angle that points the wheels exactly along the velocity IS the slip angle,
    // so the assist is simply (slip angle - dead zone) x assist, fading in with speed.
    // The player's own steering is added on top, so steering into the slide still widens the angle.
    // Set counterSteerAssist to 0 to turn it off.
    private float CounterSteer()
    {
        if (InReverse || counterSteerAssist <= 0f) return 0f;

        float speedGate = Mathf.InverseLerp(counterSteerMinKmh, counterSteerMinKmh * 2f + 1f, SpeedKmh);
        if (speedGate <= 0f) return 0f;

        float beyondDeadZone = Mathf.Max(0f, Mathf.Abs(slipAngle) - counterSteerDeadZone);
        if (beyondDeadZone <= 0f) return 0f;

        // Help unwind a slide when the driver centers the steering.
        float returning = 1f - Mathf.Clamp01(Mathf.Abs(steerSmooth) * 2f);
        float correction = Mathf.Min(8f, beyondDeadZone * counterSteerAssist * (1f + returning));
        return Mathf.Sign(slipAngle) * correction * speedGate;
    }

    // --- tire grip: load sensitivity + combined slip ------------------------------

    // Tire load, slip and contact determine grip independently of the HUD drift state.
    private void UpdateFrontGrip(float dt)
    {
        float a = UpdateWheelGrip(0, gripFront, dt);
        float b = UpdateWheelGrip(1, gripFront, dt);
        frontGripFactor = (a + b) * 0.5f;
    }

    private void UpdateRearGrip(float dt)
    {
        float a = UpdateWheelGrip(2, gripRear, dt);
        float b = UpdateWheelGrip(3, gripRear, dt);
        rearGripFactor = (a + b) * 0.5f;
    }

    // Returns the side-grip multiplier of this wheel.
    private float UpdateWheelGrip(int i, float baseGrip, float dt)
    {
        WheelSlipData d = slipData[i];
        WheelFrictionCurve curve = wheels[i].sidewaysFriction;
        float targetSide = 1f;
        float targetForward = 1f;

        if (d.grounded)
        {
            // Weight transfer cost: the WheelCollider already makes grip grow with load. Real tires gain
            // less than that, so load moved between tires (braking, throttle, cornering) costs total grip.
            float loadRatio = Mathf.Clamp(d.load / Mathf.Max(staticLoad[i], 1f), 0f, 3f);
            float loadMul = Mathf.Clamp(1f - loadSensitivity * (loadRatio - 1f), 0.6f, 1.4f);

            // Friction circle: a spinning or locked wheel has less side grip left.
            float u = Mathf.Clamp01(Mathf.Abs(d.forwardSlip) / Mathf.Max(combinedSlipReference, 0.05f));
            float sideKeep = 1f - combinedSlipGripLoss * Mathf.SmoothStep(0f, 1f, u);

            targetSide = loadMul * sideKeep;
            float lateralSlip = Mathf.InverseLerp(curve.extremumSlip, curve.asymptoteSlip, Mathf.Abs(d.sidewaysSlip));
            targetForward = loadMul * Mathf.Lerp(1f, 0.75f, lateralSlip);
        }

        // Smooth it, so the grip change does not feed back into the slip and jitter.
        float k = 1f - Mathf.Exp(-gripResponse * dt);
        latGripState[i] = Mathf.Lerp(latGripState[i], targetSide, k);
        fwdGripState[i] = Mathf.Lerp(fwdGripState[i], targetForward, k);

        // Soften the first tire impulse on touchdown. Short skips over bumps
        // only reduce grip slightly, while a jump takes 0.12 s to settle.
        contactGrip[i] = Mathf.MoveTowards(contactGrip[i], d.grounded ? 1f : 0.58f,
            (d.grounded ? 3.5f : 2f) * dt);
        float lateral = latGripState[i] * contactGrip[i];
        curve.stiffness = baseGrip * lateral;
        wheels[i].sidewaysFriction = curve;
        SetForwardGrip(wheels[i], gripForward * fwdGripState[i] * contactGrip[i]);
        return lateral;
    }

    private void SetForwardGrip(WheelCollider wheel, float stiffness)
    {
        WheelFrictionCurve f = wheel.forwardFriction;
        f.stiffness = stiffness;
        wheel.forwardFriction = f;
    }

    // --- resistance & stability ---------------------------------------------------------
    private void ApplyResistanceAndStability()
    {
        Vector3 vel = Velocity;
        float spd = vel.magnitude;

        if (spd > 0.1f)
        {

            float rolling = rollingResistance * (1f + spd * rollingResistanceSpeedGain) * (groundedCount / 4f);
            rb.AddForce(-vel / spd * (rolling + airDrag * spd * spd));
        }

        rb.AddForce(-transform.up * downforce * spd);

        // Let the car follow the ramp, then damp continued nose rotation in flight.
        if (groundedCount == 0 && transform.up.y > 0.5f)
        {
            float pitchRate = Vector3.Dot(rb.angularVelocity, transform.right);
            rb.AddTorque(-transform.right * pitchRate * 2f, ForceMode.Acceleration);
        }

        ApplyAntiRoll(FrontLeft, FrontRight, antiRoll);
        ApplyAntiRoll(RearLeft, RearRight, antiRoll * 0.70f);
    }

    private void DampenGrowingSlide()
    {
        if (forwardSpeedMS < 4f ||
            !slipData[RearLeft].grounded || !slipData[RearRight].grounded)
            return;

        Vector3 up = transform.up;
        float yawRate = Vector3.Dot(rb.angularVelocity, up);
        if (yawRate * slipAngle >= 0f)
            return;

        // Build damping as the rear starts to slide, then blend it back in
        // as the handbrake releases instead of switching on all at once.
        float amount = Mathf.InverseLerp(2f, 18f, Mathf.Abs(slipAngle));
        amount *= 1f - 0.75f * handbrakePedal;
        rb.AddTorque(-up * (yawRate * spinDamping * amount), ForceMode.Acceleration);
    }

    private void ApplyAntiRoll(int left, int right, float rate)
    {
        if (!slipData[left].grounded || !slipData[right].grounded)
            return;

        float leftTravel = SuspensionExtension(left);
        float rightTravel = SuspensionExtension(right);
        float force = (leftTravel - rightTravel) * rate;
        rb.AddForceAtPosition(-transform.up * force, WheelCenter(left));
        rb.AddForceAtPosition(transform.up * force, WheelCenter(right));
    }

    private float SuspensionExtension(int index)
    {
        wheels[index].GetWorldPose(out Vector3 hub, out _);
        float extension = Vector3.Dot(WheelCenter(index) - hub, transform.up);
        return Mathf.Clamp01(extension / wheels[index].suspensionDistance);
    }

    // =====================================================================
    //  VISUALS
    // =====================================================================

    private void LateUpdate()
    {
        for (int i = 0; i < 4; i++)
        {
            if (meshes[i] == null) continue;

            wheels[i].GetWorldPose(out Vector3 pos, out Quaternion rot);
            Quaternion finalRot = rot * meshOffset[i];
            meshes[i].SetPositionAndRotation(pos - finalRot * meshCenterOffset[i], finalRot);
            if (auraVisuals)
                auraVisuals.SetBrake(i, pos, wheels[i].transform.rotation, wheels[i].steerAngle);
            else if (g36Visuals)
                g36Visuals.SetCaliper(i, pos, wheels[i].transform.rotation, wheels[i].steerAngle);
        }
        if (g36Visuals)
            g36Visuals.SetCockpit(steerAngle * SteeringRatio, SpeedKmh, EngineRpm);
    }

    // Press R to put the car back on its wheels.
    private void ResetUpright()
    {
        var stage = FindFirstObjectByType<PineRidgeStageClock>();
        if (stage && stage.RecoverCar(this)) return;
        ResetVehiclePose(rb.position + Vector3.up, Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
    }

    public Vector3 RoadPosePosition(Vector3 center, Quaternion rotation)
    {
        // Put the fully extended tires just clear of the pavement, even after a rollover.
        Vector3 axle = Vector3.zero;
        float clearance = 0f;
        for (int i = 0; i < wheels.Length; i++)
        {
            Vector3 local = Quaternion.Inverse(transform.rotation) * (WheelCenter(i) - transform.position);
            axle += local;
            clearance = Mathf.Max(clearance, wheels[i].radius + wheels[i].suspensionDistance - local.y);
        }
        axle /= wheels.Length;
        axle.y = -clearance - .035f;
        return center - rotation * axle;
    }

    public void ResetVehiclePose(Vector3 position, Quaternion rotation)
    {
        if (rb == null || wheels == null) return;
        if (g36Visuals) g36Visuals.RepairPanels();
        StopVibration();
        transform.SetPositionAndRotation(position, rotation);
        rb.position = position;
        rb.rotation = rotation;
#if UNITY_6000_0_OR_NEWER
        rb.linearVelocity = Vector3.zero;
#else
        rb.velocity = Vector3.zero;
#endif
        rb.angularVelocity = Vector3.zero;

        steerAngle = 0f;
        steerSmooth = 0f;
        speedMS = forwardSpeedMS = slipAngle = 0f;
        appliedThrottle = brakePedal = handbrakePedal = 0f;
        EngineThrottle = EngineTorqueNm = 0f;
        reverseSelected = false;
        reverseHoldTime = driveContactTime = 0f;
        Gear = selectedGear = 0;
        neutralRequested = manualNeutral = false;
        driveSupport = 1f;
        stoppedIdleTime = downshiftDelay = 0f;
        queuedShift = 0;
        filteredWheelRpm = 0f;
        reengagingAfterUpshift = false;
        launchWheelTorque = 0f;
        shiftTimeRemaining = shiftCooldown = manualShiftHold = 0f;
        limiterActive = false;
        engineOmega = EngineIdleRpm * RpmToRad;
        clutchEngagement = 0f;
        clutchTravel = 1f;
        for (int i = 0; i < 4; i++)
        {
            contactGrip[i] = 1f;
            latGripState[i] = 1f;
            fwdGripState[i] = 1f;
            absPressure[i] = 1f;
            wheels[i].motorTorque = wheels[i].brakeTorque = 0f;
        }
        rearGripFactor = 1f;
        frontGripFactor = 1f;
        EndDrift();
    }

    // =====================================================================
    //  DEBUG DISPLAY (toggle with debugToggleKey, default F1)
    // =====================================================================

    private void OnGUI()
    {
        if (!showDebug) return;

        if (debugLabel == null)
        {
            debugLabel = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true };
            debugLabel.normal.textColor = Color.white;
        }

        // Scale with screen height so it stays readable on 1440p / 4K.
        float scale = Mathf.Max(0.75f, Screen.height / 1080f);
        Matrix4x4 previousMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

        const float w = 360f;
        const float h = 235f;   // taller, 2 new lines

        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(new Rect(10f, 10f, w, h), Texture2D.whiteTexture);
        GUI.color = Color.white;

        string state = isDrifting
            ? "<color=#5CFF7A><b>DRIFTING</b></color>"
            : "<color=#BBBBBB>grip</color>";

        string text =
            "State: " + state + "\n" +
            "Speed: " + SpeedKmh.ToString("0") + " km/h\n" +
            "Slip angle: " + slipAngle.ToString("0.0") + " deg\n" +
            "Drift time: " + DriftDuration.ToString("0.0") + " s  (last " + lastDriftDuration.ToString("0.0") + " s)\n" +
            "Grip front: " + frontGripFactor.ToString("0.00") + "   rear: " + rearGripFactor.ToString("0.00") + "\n" +
            "Throttle: " + throttleInput.ToString("0.00") + "   Handbrake: " + (handbrakeHeld ? "ON" : "off") + "\n" +
            "Gear: " + (Gear < 0 ? "R" : Gear == 0 ? "N" : Gear.ToString()) + "   RPM: " + EngineRpm.ToString("0") + "\n" +
            "Steering wheel: " + (steerAngle * SteeringRatio).ToString("0") + " deg\n" +
            "Wheel slip FL/FR/RL/RR: " +
            slipData[0].slip01.ToString("0.0") + " " + slipData[1].slip01.ToString("0.0") + " " +
            slipData[2].slip01.ToString("0.0") + " " + slipData[3].slip01.ToString("0.0") + "\n" +
            "Load FL/FR/RL/RR (kN): " +
            (slipData[0].load / 1000f).ToString("0.0") + " " + (slipData[1].load / 1000f).ToString("0.0") + " " +
            (slipData[2].load / 1000f).ToString("0.0") + " " + (slipData[3].load / 1000f).ToString("0.0");

        GUI.Label(new Rect(20f, 16f, w - 20f, h - 40f), text, debugLabel);

        // Slip angle bar: marker moves left/right, full width = +/- maxDriftAngle.
        Rect bar = new Rect(20f, h - 8f, w - 20f, 8f);
        GUI.color = new Color(1f, 1f, 1f, 0.25f);
        GUI.DrawTexture(bar, Texture2D.whiteTexture);
        float centerX = bar.x + bar.width * 0.5f;
        float markerX = centerX + Mathf.Clamp(slipAngle / maxDriftAngle, -1f, 1f) * bar.width * 0.5f;
        GUI.color = Color.white;
        GUI.DrawTexture(new Rect(centerX - 1f, bar.y - 2f, 2f, bar.height + 4f), Texture2D.whiteTexture);
        GUI.color = isDrifting ? new Color(0.36f, 1f, 0.48f) : Color.white;
        GUI.DrawTexture(new Rect(markerX - 3f, bar.y - 3f, 6f, bar.height + 6f), Texture2D.whiteTexture);

        GUI.color = Color.white;
        GUI.matrix = previousMatrix;
    }
}

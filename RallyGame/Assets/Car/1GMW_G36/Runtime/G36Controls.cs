using UnityEngine;

// Visual linkage only. Read the assisted pedals and actual gearbox, including
// interrupted shifts, so all input devices and automatic changes use the same rig.
[DisallowMultipleComponent]
public sealed class G36Controls : MonoBehaviour
{
    [SerializeField] private Transform shifter, lever, releaseButton;
    [SerializeField] private Transform gas, brake, clutch, gasLink;

    private WhellContoll car;
    private Vector3 buttonRest;
    private Vector2 stick, velocity;
    private float pull, release, accelerator, serviceBrake, clutchPedal;

    private void Awake()
    {
        car = GetComponentInParent<WhellContoll>();
        buttonRest = releaseButton.localPosition;
    }

    private void OnEnable()
    {
        if (!car) return;
        stick = Gate(car.Gear);
        velocity = Vector2.zero;
        pull = car.Handbrake;
        release = car.HandbrakeHeld ? 1f : 0f;
        accelerator = car.Throttle;
        serviceBrake = car.Brake;
        clutchPedal = car.Clutch;
        Pose();
    }

    // Same pattern as the cap: R 1 3 5 above, 2 4 6 below.
    private static Vector2 Gate(int gear)
    {
        if (gear < 0) return new Vector2(-1.72f, 1f);
        if (gear == 0) return Vector2.zero;
        return new Vector2((gear - 1) / 2 - 1, (gear & 1) == 1 ? 1f : -1f);
    }

    private static Vector2 ShiftPath(int gear, int target, float t)
    {
        Vector2 a = Gate(gear), b = Gate(target);
        if (gear == target) return a;
        if (a.x == b.x) return Vector2.Lerp(a, b, Mathf.SmoothStep(0f, 1f, t));
        // Release the detent, cross the neutral channel, then engage the next slot.
        return new Vector2(Mathf.SmoothStep(a.x, b.x, Mathf.InverseLerp(.30f, .66f, t)),
            Mathf.SmoothStep(a.y, 0, t / .34f) + Mathf.SmoothStep(0, b.y, Mathf.InverseLerp(.62f, .98f, t)));
    }

    private static float Follow(float value, float target, float rate, float dt)
    {
        if (Mathf.Abs(target - value) < .0005f) return target;
        return Mathf.Lerp(value, target, 1f - Mathf.Exp(-rate * dt));
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (!car || dt <= 0f) return;
        Vector2 goal = ShiftPath(car.Gear, car.ShiftTarget, car.ShiftProgress);
        stick = Vector2.SmoothDamp(stick, goal, ref velocity, .022f, Mathf.Infinity, dt);
        // Button leads the ratchet on the way up and stays in until the lever seats.
        pull = Follow(pull, car.Handbrake, car.HandbrakeHeld ? 37f : 49f, dt);
        release = Follow(release, car.HandbrakeHeld || pull > .07f ? 1f : 0f, 68f, dt);
        accelerator = Follow(accelerator, car.Throttle, 61f, dt);
        serviceBrake = Follow(serviceBrake, car.Brake, 58f, dt);
        clutchPedal = Follow(clutchPedal, car.Clutch, car.Clutch > clutchPedal ? 45f : 30f, dt);
        Pose();
    }

    private void Pose()
    {
        shifter.localRotation = Quaternion.Euler(9.4f * stick.y, 0, -8f * stick.x);
        lever.localRotation = Quaternion.AngleAxis(-17.5f * Mathf.SmoothStep(0, 1, pull), Vector3.right);
        releaseButton.localPosition = buttonRest - Vector3.forward * (.005f * release);

        // Floor-hinged accelerator. The two suspended pedals swing the other way.
        gas.localRotation = Quaternion.AngleAxis(6.6f * accelerator, Vector3.right);
        gasLink.localRotation = Quaternion.AngleAxis(-35f * accelerator, Vector3.right);
        brake.localRotation = Quaternion.AngleAxis(-10f * (serviceBrake * (1.3f - .3f * serviceBrake)), Vector3.right);
        clutch.localRotation = Quaternion.AngleAxis(-23f * clutchPedal, Vector3.right);
    }
}

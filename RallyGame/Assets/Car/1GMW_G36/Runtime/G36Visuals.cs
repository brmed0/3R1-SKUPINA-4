using UnityEngine;

// The controller supplies the final wheel poses after it sorts the axles.
[DisallowMultipleComponent]
public sealed class G36Visuals : MonoBehaviour
{
    public Transform steeringWheel;
    public Transform speedNeedle;
    public Transform rpmNeedle;
    [Tooltip("Front left, front right, rear left, rear right")]
    public Transform[] calipers;

    public void SetCaliper(int index, Vector3 hub, Quaternion wheelMount, float steer)
    {
        if (index >= calipers.Length || !calipers[index]) return;
        // The carrier follows steering and suspension but never axle spin.
        calipers[index].SetPositionAndRotation(hub, wheelMount * Quaternion.Euler(0, steer, 0));
    }

    public void SetCockpit(float steeringDegrees, float kmh, float rpm)
    {
        // The parents define the actual column and gauge axes in the Blender model.
        if (steeringWheel) steeringWheel.localRotation = Quaternion.AngleAxis(-steeringDegrees, Vector3.forward);
        if (speedNeedle) speedNeedle.localRotation = Quaternion.AngleAxis(-244f * Mathf.Clamp01(kmh / 280f), Vector3.forward);
        if (rpmNeedle) rpmNeedle.localRotation = Quaternion.AngleAxis(-244f * Mathf.Clamp01(rpm / 8000f), Vector3.forward);
    }
}

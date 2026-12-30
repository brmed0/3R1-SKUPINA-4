using UnityEngine;

// References on the separate Aura prefab. The E36 does not use this component.
public sealed class AuraVehicleVisuals : MonoBehaviour
{
    [SerializeField] private Transform[] wheels = new Transform[4];
    [SerializeField] private Transform[] brakes = new Transform[4];
    [SerializeField] private float wheelRadius = .33f;

    public float WheelRadius => wheelRadius;
    public Transform Wheel(int index) => wheels[index];
    public void Bind(Transform[] wheelPivots, Transform[] brakePivots, float radius)
    {
        wheels = wheelPivots;
        brakes = brakePivots;
        wheelRadius = radius;
    }
    public void SetBrake(int index, Vector3 hub, Quaternion mount, float steer)
    {
        if (brakes[index])
            brakes[index].SetPositionAndRotation(hub, mount * Quaternion.Euler(0, steer, 0));
    }
}

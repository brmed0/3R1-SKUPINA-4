using UnityEngine;
using UnityEngine.SceneManagement;

// The vehicle is chosen by enabling its GameObject in the scene before play.
public static class VehicleSceneBinding
{
    public static WhellContoll Resolve(WhellContoll configured, Scene scene)
    {
        if (configured && configured.isActiveAndEnabled) return configured;
        foreach (var vehicle in Object.FindObjectsByType<WhellContoll>(FindObjectsInactive.Exclude))
            if (vehicle.gameObject.scene == scene && vehicle.isActiveAndEnabled) return vehicle;
        return configured;
    }

    public static CarTelemetry Telemetry(CarTelemetry configured, Scene scene)
    {
        var owner = configured ? configured.GetComponent<WhellContoll>() : null;
        var vehicle = Resolve(owner, scene);
        return vehicle ? vehicle.GetComponent<CarTelemetry>() : configured;
    }
}

using System.Collections.Generic;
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

    // Only the visible panels deform. No collider or shared model asset is edited.
    const float MaxDent = .72f;
    const float ContactTolerance = .85f;
    readonly Dictionary<MeshFilter, (Mesh original, Mesh dented)> damage = new();
    readonly List<Vector3> vertices = new List<Vector3>();
    readonly List<Vector3> normals = new List<Vector3>();
    readonly List<Vector3> factory = new List<Vector3>();
    MeshFilter[] panels;

    public void Dent(Collision hit, Vector3 inward, float closingSpeed)
    {
        if (closingSpeed < 9f || !SettingsMenu.SoftBodyEnabled) return;
        if (panels == null)
        {
            var body = transform.Find("Body");
            if (!body) return;
            panels = System.Array.FindAll(body.GetComponentsInChildren<MeshFilter>(), panel =>
            {
                string part = panel.name;
                return panel.sharedMesh && panel.sharedMesh.isReadable && part != "Mirror" &&
                    part != "Windshield" && part != "Back_Glass" &&
                    !part.EndsWith("_WINDSHIELD", System.StringComparison.Ordinal);
            });
        }

        // A flat barrier gives several contacts. Use the centre of its contact patch.
        Vector3 point = Vector3.zero;
        int contacts = 0;
        for (int i = 0; i < hit.contactCount; i++)
        {
            var contact = hit.GetContact(i);
            if (Vector3.Dot(inward, contact.normal) < .85f) continue;
            point += contact.point;
            contacts++;
        }
        if (contacts == 0) return;
        point /= contacts;

        // The box collider extends beyond the sheet metal at the bumper corners.
        Vector3 centre = point;
        float nearest = ContactTolerance * ContactTolerance;
        foreach (var panel in panels)
        {
            if (!panel) continue;
            var mesh = panel.sharedMesh;
            Vector3 local = panel.transform.InverseTransformPoint(point);
            if (mesh.bounds.SqrDistance(local) > nearest) continue;
            mesh.GetVertices(vertices);
            foreach (var v in vertices)
            {
                float sq = (v - local).sqrMagnitude;
                if (sq >= nearest) continue;
                nearest = sq;
                centre = panel.transform.TransformPoint(v);
            }
        }
        if (nearest >= ContactTolerance * ContactTolerance) return;

        // Use the energy normal to the barrier. A glancing scrape stays shallow.
        float energy = Mathf.InverseLerp(9f * 9f, 27f * 27f, closingSpeed * closingSpeed);
        float crush = Mathf.SmoothStep(0f, 1f, energy);
        float radius = Mathf.Lerp(.32f, 1.62f, Mathf.Sqrt(energy));
        float depth = .012f + .64f * crush;
        foreach (var panel in panels)
        {
            if (!panel) continue;
            Deform(panel, centre, inward, radius, depth);
        }
    }

    // A broad compressed nose or tail, with a raised fold behind the impact.
    // Evaluate the same displacement on trim, lamps and bodywork to keep seams together.
    static Vector3 Crush(Vector3 p, Vector3 centre, Vector3 push, float radius, float depth)
    {
        Vector3 d = p - centre;
        float falloff = Mathf.Clamp01(1f - d.sqrMagnitude / (radius * radius));
        float end = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.25f, 1.95f, Mathf.Abs(centre.z)));
        float weight = falloff * falloff;
        float side = Mathf.InverseLerp(.48f, .8f, Mathf.Abs(p.x));
        float arch = side * Mathf.Clamp01(1f - Mathf.Abs(Mathf.Abs(p.z) - 1.34f) / .56f);
        float amount = Mathf.Min(depth, Mathf.Lerp(.24f, MaxDent, end)) * weight * (1f - .92f * arch);
        float sheet = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.28f, .67f, p.y));
        float behind = Vector3.Dot(d, push);
        float ridge = Mathf.Max(0f, 1f - Mathf.Abs(behind - .48f) / .32f);
        float buckle = amount * end * sheet * (.20f + .85f * ridge);
        float crease = Mathf.Sin(behind * 29f + d.y * 11f + d.x * 5f);
        return (push * (1f + .055f * crease) + Vector3.up * (.055f * crease)) * amount
            + Vector3.up * buckle;
    }

    void Deform(MeshFilter panel, Vector3 point, Vector3 inward, float radius, float depth)
    {
        var mesh = panel.sharedMesh;
        Vector3 local = panel.transform.InverseTransformPoint(point);
        var toCar = transform.worldToLocalMatrix * panel.transform.localToWorldMatrix;
        var toPanel = toCar.inverse;
        Vector3 centre = transform.InverseTransformPoint(point);
        Vector3 push = transform.InverseTransformDirection(inward);
        Vector3 Offset(Vector3 v) => toPanel.MultiplyVector(
            Crush(toCar.MultiplyPoint3x4(v), centre, push, radius, depth));
        float radiusSq = radius * radius;
        if (mesh.bounds.SqrDistance(local) >= radiusSq) return;
        mesh.GetVertices(vertices);
        mesh.GetNormals(normals);
        bool hasDamage = damage.TryGetValue(panel, out var meshes);
        if (hasDamage) meshes.original.GetVertices(factory);

        bool changed = false;
        for (int i = 0; i < vertices.Count; i++)
        {
            Vector3 delta = vertices[i] - local;
            float weight = 1f - delta.sqrMagnitude / radiusSq;
            if (weight <= 0f) continue;
            Vector3 start = hasDamage ? factory[i] : vertices[i];
            Vector3 v = vertices[i];
            Vector3 shift = Offset(v);
            vertices[i] = start + Vector3.ClampMagnitude(v + shift - start, MaxDent);
            // Transform the original smooth normal using the deformed tangent plane.
            if (normals.Count == vertices.Count)
            {
                Vector3 n = normals[i];
                Vector3 a = Vector3.Cross(n, Mathf.Abs(n.y) < .9f ? Vector3.up : Vector3.right).normalized * .003f;
                Vector3 b = Vector3.Cross(n, a);
                Vector3 bent = Vector3.Cross(a + Offset(v + a) - shift, b + Offset(v + b) - shift);
                if (bent.sqrMagnitude > 1e-14f) normals[i] = bent / bent.magnitude;
            }
            changed = true;
        }
        if (!changed) return;
        if (!hasDamage)
        {
            var source = mesh;
            mesh = Instantiate(source);
            damage.Add(panel, (source, mesh));
            panel.sharedMesh = mesh;
        }
        mesh.SetVertices(vertices);
        if (normals.Count == vertices.Count) mesh.SetNormals(normals);
        mesh.RecalculateBounds();
    }

    public void RepairPanels()
    {
        foreach (var pair in damage)
        {
            if (pair.Key && pair.Key.sharedMesh == pair.Value.dented)
                pair.Key.sharedMesh = pair.Value.original;
            Destroy(pair.Value.dented);
        }
        damage.Clear();
    }

    void OnDestroy() => RepairPanels();
}

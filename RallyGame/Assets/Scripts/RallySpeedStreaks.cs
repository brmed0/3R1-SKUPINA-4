using UnityEngine;
using UnityEngine.UI;

// One transparent mesh behind the driving HUD. Each streak gets a new angle on respawn.
public sealed class RallySpeedStreaks : MaskableGraphic
{
    private float strength;
    private float travel;

    public void Advance(float amount, float dt)
    {
        if (amount <= 0f && strength <= 0f) return;
        strength = amount;
        travel += dt * Mathf.Lerp(1.6f, 4.2f, amount);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect bounds = rectTransform.rect;
        if (strength <= 0f || bounds.width <= 0f || bounds.height <= 0f) return;

        for (int i = 0; i < 22; i++)
        {
            float clock = travel + i * 0.618034f;
            int cycle = Mathf.FloorToInt(clock);
            float progress = clock - cycle;
            uint seed = (uint)(cycle * 997 + i * 313 + 1);
            float height = Mathf.Lerp(-0.88f, 0.78f, RandomFraction(seed));
            Vector2 ray = new Vector2((i % 2 == 0 ? -1f : 1f) * bounds.width, height * bounds.height) * 0.5f;
            float radius = Mathf.Lerp(0.69f, 1.12f, progress);
            float length = Mathf.Lerp(0.035f, 0.19f, strength) * (0.6f + RandomFraction(seed + 19u) * 0.4f);
            Vector2 head = bounds.center + ray * radius;
            Vector2 tail = head - ray * length;
            Vector2 normal = Vector2.Perpendicular(ray.normalized) * bounds.height * 0.0012f;
            Color32 bright = new Color(1f, 0.98f, 0.90f, 0.42f * strength * Mathf.Sin(progress * Mathf.PI));
            int start = mesh.currentVertCount;
            mesh.AddVert(tail, Color.clear, Vector2.zero);
            mesh.AddVert(head - normal, bright, Vector2.zero);
            mesh.AddVert(head + normal, bright, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
        }
    }

    private static float RandomFraction(uint seed)
    {
        seed ^= seed >> 16;
        seed = unchecked(seed * 0x7feb352du);
        seed ^= seed >> 15;
        return (seed & 0xffffu) / 65535f;
    }
}

using UnityEngine;
using UnityEngine.Rendering.Universal;

// The G36 has three UV islands on one renderer. Share one wide rear view
// between them and keep the original polished material for exterior shots.
[DisallowMultipleComponent]
public sealed class G36Mirrors : MonoBehaviour
{
    [SerializeField] private MeshRenderer glass;
    [SerializeField] private Shader mirrorShader;
    [SerializeField, Range(15, 90)] private int refreshRate = 45;

    private Camera rear;
    private RenderTexture feed;
    private Material original, live;
    private double nextFrame;
    private bool showing;

    public void Show(Camera driver)
    {
        if (!isActiveAndEnabled || !glass || !mirrorShader) return;
        if (!rear) CreateFeed(driver);

        double now = Time.unscaledTimeAsDouble;
        rear.enabled = !showing || !feed.IsCreated() || (Time.timeScale > 0 && now >= nextFrame);
        if (rear.enabled) nextFrame = now + 1.0 / Mathf.Min(refreshRate, RallyGraphics.MirrorFpsLimit);
        if (showing) return;
        glass.sharedMaterial = live;
        showing = true;
    }

    public void Hide()
    {
        if (!showing) return;
        if (rear) rear.enabled = false;
        if (glass) glass.sharedMaterial = original;
        showing = false;
    }

    private void CreateFeed(Camera driver)
    {
        original = glass.sharedMaterial;
        feed = new RenderTexture(768, 256, 24, RenderTextureFormat.ARGB32)
        {
            name = "G36 rear view", wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        live = new Material(mirrorShader) { mainTexture = feed };
        var mount = new GameObject("G36 mirror camera");
        mount.transform.SetParent(transform, false);
        // Just beyond the rear window so the cabin and mirror glass cannot
        // enter the feed. Keep roll and pitch relative to the car on crests.
        mount.transform.SetLocalPositionAndRotation(new Vector3(0, 1.01f, -1.76f),
            Quaternion.Euler(4f, 180f, 0));
        rear = mount.AddComponent<Camera>();
        rear.enabled = false;
        rear.targetTexture = feed;
        rear.depth = driver.depth - 1f;
        rear.aspect = (float)feed.width / feed.height;
        rear.fieldOfView = 40f;
        rear.nearClipPlane = 0.1f;
        rear.farClipPlane = Mathf.Min(200f, driver.farClipPlane);
        rear.clearFlags = CameraClearFlags.Skybox;
        rear.backgroundColor = driver.backgroundColor;
        rear.cullingMask = driver.cullingMask & ~(1 << LayerMask.NameToLayer("UI"));
        rear.allowHDR = false;
        rear.allowMSAA = false;
        var data = rear.GetUniversalAdditionalCameraData();
        data.renderShadows = false;
        data.renderPostProcessing = false;
        data.requiresDepthTexture = false;
        data.requiresColorTexture = false;
    }

    private void OnDisable() => Hide();

    private void OnDestroy()
    {
        if (rear)
        {
            rear.targetTexture = null;
            Destroy(rear.gameObject);
        }
        if (live) Destroy(live);
        if (feed) Destroy(feed);
    }
}

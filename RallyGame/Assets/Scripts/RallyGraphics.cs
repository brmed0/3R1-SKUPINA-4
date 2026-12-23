using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Apply the preset to a runtime copy. Leave the project's URP asset untouched.
public static class RallyGraphics
{
    static UniversalRenderPipelineAsset runtime;
    static RenderPipelineAsset originalOverride;
    static UniversalRenderPipelineAsset original;
    public static float TreeDetailScale { get; private set; } = 1f;
    public static float ForestRangeScale { get; private set; } = 1f;
    public static int GrassDensity { get; private set; } = 4;
    public static int MirrorFpsLimit { get; private set; } = 90;

    public static void Apply(int quality)
    {
        bool low = quality == 0;
        bool high = quality == 2;
        TreeDetailScale = high ? 1f : low ? .65f : .82f;
        ForestRangeScale = high ? 1f : low ? .77f : .9f;
        GrassDensity = high ? 4 : low ? 2 : 3;
        MirrorFpsLimit = high ? 90 : low ? 24 : 30;

        if (high)
        {
            RestorePipeline();
            return;
        }

        if (!runtime)
        {
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset source)) return;
            original = source;
            originalOverride = QualitySettings.renderPipeline;
            runtime = Object.Instantiate(source);
            runtime.hideFlags = HideFlags.HideAndDontSave;
            Application.quitting += RestorePipeline;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += RestorePipeline;
#endif
        }
        runtime.renderScale = original.renderScale * (low ? .7f : .85f);
        runtime.shadowDistance = Mathf.Min(original.shadowDistance, low ? 22f : 35f);
        runtime.shadowCascadeCount = low ? 1 : original.shadowCascadeCount;
        if (QualitySettings.renderPipeline != runtime) QualitySettings.renderPipeline = runtime;
    }

    static void RestorePipeline()
    {
        if (!runtime) return;
        if (QualitySettings.renderPipeline == runtime) QualitySettings.renderPipeline = originalOverride;
        if (Application.isPlaying) Object.Destroy(runtime);
        else Object.DestroyImmediate(runtime);
        original = null;
        runtime = null;
        originalOverride = null;
        Application.quitting -= RestorePipeline;
#if UNITY_EDITOR
        UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= RestorePipeline;
#endif
    }
}


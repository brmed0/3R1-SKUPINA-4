using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

// Runs before post processing and the overlay HUD, only on the active driving view.
public sealed class RallyPeripheralBlur : ScriptableRendererFeature
{
    [SerializeField] private Shader shader;
    private Material material;
    private SpeedPass pass;
    private static readonly int Strength = Shader.PropertyToID("_SpeedBlur");

    public override void Create()
    {
        CoreUtils.Destroy(material);
        material = shader != null ? CoreUtils.CreateEngineMaterial(shader) : null;
        pass = new SpeedPass(material);
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
    {
        Camera camera = data.cameraData.camera;
        if (material == null || camera.cameraType != CameraType.Game ||
            !camera.TryGetComponent(out FollowCamera view) || !view.isActiveAndEnabled || view.PeripheralBlur < 0.001f)
            return;

        material.SetFloat(Strength, view.PeripheralBlur);
        renderer.EnqueuePass(pass);
    }

    protected override void Dispose(bool disposing) => CoreUtils.Destroy(material);

    private sealed class SpeedPass : ScriptableRenderPass
    {
        private readonly Material material;

        internal SpeedPass(Material material)
        {
            this.material = material;
            renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var buffers = frame.Get<UniversalResourceData>();
            if (buffers.isActiveTargetBackBuffer) return;
            var source = buffers.activeColorTexture;
            var descriptor = graph.GetTextureDesc(source);
            descriptor.name = "Rally peripheral blur";
            descriptor.clearBuffer = false;
            var output = graph.CreateTexture(descriptor);
            graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(source, output, material, 0),
                passName: descriptor.name);
            buffers.cameraColor = output;
        }
    }
}

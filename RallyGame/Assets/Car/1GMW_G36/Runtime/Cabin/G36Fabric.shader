Shader "G36/Cabin Fabric"
{
    Properties
    {
        [MainTexture] _BaseMap("Baked fabric", 2D) = "white" {}
        [MainColor][HDR] _BaseColor("Fabric tint", Color) = (1,1,1,1)
        _SpecColor("Fiber sheen at grazing angles", Color) = (0.25,0.25,0.25,1)
        [HideInInspector] _Cull("Cull", Float) = 0
        [HideInInspector] _ZWrite("Depth write", Float) = 1
        [HideInInspector] _AlphaToMask("Alpha to mask", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Fabric"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LitPassVertex
            #pragma fragment FabricFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #define _SPECULARHIGHLIGHTS_OFF 1
            #define _ENVIRONMENTREFLECTIONS_OFF 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            half4 FabricFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                SurfaceData cloth;
                InitializeStandardLitSurfaceData(input.uv, cloth);
                InputData lighting;
                InitializeInputData(input, cloth.normalTS, lighting);
                InitializeBakedGIData(input, lighting);

                // Short fibers scatter more light across the silhouette.
                // Keep both the nap and the weave under the scene lighting.
                half facing = saturate(abs(dot(lighting.normalWS, lighting.viewDirectionWS)));
                half grazing = 1.0h - facing;
                half nap = grazing * (0.36h + 0.64h * grazing);
                cloth.albedo += _SpecColor.rgb * nap;
                half4 result = UniversalFragmentPBR(lighting, cloth);
                result.rgb = MixFog(result.rgb, lighting.fogCoord);
                return half4(result.rgb, 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
        UsePass "Universal Render Pipeline/Lit/MotionVectors"
    }
    FallBack "Universal Render Pipeline/Lit"
}

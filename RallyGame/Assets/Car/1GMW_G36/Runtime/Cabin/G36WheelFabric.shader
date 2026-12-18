Shader "G36/Wheel Fabric"
{
    Properties
    {
        [MainTexture] _BaseMap("Original rim and stripe", 2D) = "white" {}
        [MainColor] _BaseColor("Carpet tint", Color) = (1,1,1,1)
        [NoScaleOffset] _Footwell("Footwell fabric", 2D) = "white" {}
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

            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            TEXTURE2D(_Footwell);
            SAMPLER(sampler_Footwell);

            half4 FabricFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                SurfaceData cloth;
                InitializeStandardLitSurfaceData(input.uv, cloth);
                InputData lighting;
                InitializeInputData(input, cloth.normalTS, lighting);
                InitializeBakedGIData(input, lighting);

                // Mirror within the carpet pile, clear of the mat binding and UV seams.
                float2 repeatUV = input.uv * float2(6.6, 6.3);
                float2 tile = 1.0 - abs(frac(repeatUV * 0.5) * 2.0 - 1.0);
                float2 span = float2(206.0, 216.0) / 2048.0;
                float2 fabricUV = float2(22.0, 1684.0) / 2048.0 + tile * span;
                half3 pile = SAMPLE_TEXTURE2D_GRAD(_Footwell, sampler_Footwell, fabricUV,
                    ddx(repeatUV) * span, ddy(repeatUV) * span).rgb;
                // The original red marker rotates with the wheel.
                half3 stripe = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb
                             * half3(5.65h, 5.47h, 5.25h);
                half mask = smoothstep(0.13h, 0.42h, (stripe.r - stripe.g) / max(stripe.r, 0.001h));
                cloth.albedo = lerp(pile * _BaseColor.rgb, stripe, mask);
                cloth.smoothness = 0.12h;
                cloth.metallic = 0.0h;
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

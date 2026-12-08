Shader "Hidden/Rally/PeripheralSpeed"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float _SpeedBlur;
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 radial = uv - float2(0.5, 0.5);
                float edge = smoothstep(0.21, 0.49, abs(radial.x));
                float2 stepUV = radial * (0.008 * edge * _SpeedBlur);
                half4 color = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
                if (edge == 0) return color;
                [unroll] for (int i = 1; i <= 4; i++)
                    color += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv - i * stepUV, 0);
                return color * 0.2;
            }
            ENDHLSL
        }
    }
}

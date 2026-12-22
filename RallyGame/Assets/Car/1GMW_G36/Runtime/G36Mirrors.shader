Shader "G36/Live Mirrors"
{
    Properties { [MainTexture] _MainTex("Rear view", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 ray : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS);
                // Each pane has 0..1 UVs. Local X separates left, centre and right.
                float side = abs(positionOS.x) > 0.5 ? sign(positionOS.x) : 0;
                float2 extent = side == 0 ? float2(0.52, 0.13) : float2(0.32, 0.24);
                float2 p = (uv * 2 - 1) * extent;
                // Aim the passenger mirror closer to the lane, retaining a view of the verge.
                float s = side > 0 ? 0.156434 : side * 0.34202;
                float c = side > 0 ? 0.987688 : (side == 0 ? 1 : 0.93969);
                o.ray = float3(c * p.x + s, p.y, c - s * p.x);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                // Invert X for mirror handedness. Capture is 40 degrees vertical, 3:1.
                float2 uv = 0.5 + (i.ray.xy / i.ray.z) * float2(-1, 3) / (6 * tan(radians(20.0)));
                half3 road = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb;
                return half4(road * half3(0.89, 0.94, 0.97), 1);
            }
            ENDHLSL
        }
    }
}

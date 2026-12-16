Shader "Hidden/Rally/PauseBlur"
{
    Properties { _MainTex ("Frame", 2D) = "white" {} }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float2 _Direction;

            half4 SamplePair(float2 uv, float2 offset)
            {
                return tex2D(_MainTex, uv - offset) + tex2D(_MainTex, uv + offset);
            }

            half4 frag(v2f_img input) : SV_Target
            {
                float2 uv = input.uv;
                float2 stepUV = _Direction * _MainTex_TexelSize.xy;
                // Gaussian with sigma 4.5 texels. Bilinear filtering combines adjacent taps.
                half4 color = tex2D(_MainTex, uv) * 0.08913316;
                color += SamplePair(uv, stepUV * 1.481490) * 0.16770994;
                color += SamplePair(uv, stepUV * 3.456897) * 0.13141578;
                color += SamplePair(uv, stepUV * 5.432513) * 0.08472283;
                color += SamplePair(uv, stepUV * 7.408452) * 0.04493723;
                color += SamplePair(uv, stepUV * 9.384821) * 0.01960870;
                color += SamplePair(uv, stepUV * 11.361721) * 0.00703894;
                return color;
            }
            ENDCG
        }
    }
}

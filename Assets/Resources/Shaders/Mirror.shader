// The cockpit's rear-view mirror: a small picture taken backwards (Cockpit.cs), shown in silvered glass with a ground edge.
Shader "Star/Mirror"
{
    Properties
    {
        _MainTex ("Picture", 2D) = "black" {}
        _Aspect ("Width / height", Float) = 4
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+20" }
        Pass
        {
            Name "Mirror"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "StarCommon.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float _Aspect;
            CBUFFER_END
            half4 _StarRoomAmb;
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct V2 { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            V2 vert(A v)
            {
                V2 o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }
            half4 frag(V2 i) : SV_Target
            {
                const float R = 0.55;
                float2 q = abs(i.uv * 2.0 - 1.0) * float2(_Aspect, 1.0);
                float sd = length(max(q - (float2(_Aspect, 1.0) - R), 0.0)) - R;          // 0 on the rim, half heights
                clip(-sd);
                half3 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb;
                c = min(c, 6.0) * half3(0.80, 0.86, 0.88);                                 // old silver: a little dark, a little green
                float bevel = smoothstep(-0.17, -0.13, sd);
                float haze = 0.6 + 0.4 * fnoise(i.uv * float2(_Aspect, 1.0) * 3.1);
                c = lerp(c, c * 0.45 + _StarRoomAmb.rgb * 1.6, bevel) + _StarRoomAmb.rgb * (0.10 + 0.34 * smoothstep(0.2, 1.0, i.uv.y)) * haze;
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

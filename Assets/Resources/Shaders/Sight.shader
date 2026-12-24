// The reflector sight of the fighter: a ring of light thrown to infinity. It stands where the guns point, wherever the pilot holds his head,
// and is seen only through the sight's own glass (a quad in the cockpit's space, z = the bore).
Shader "Star/Sight"
{
    Properties
    {
        _Color ("Colour", Color) = (0.34, 1, 0.44, 1)
        _Intensity ("Intensity", Float) = 1.9
        _Ring ("Ring (degrees)", Float) = 1.75
        _Lock ("Lock: the outer marks close in", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+20" }
        Pass
        {
            Name "Sight"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "StarCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity, _Ring, _Lock;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 d : TEXCOORD0; float2 uv : TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws);
                o.d = mul((float3x3)UNITY_MATRIX_I_M, ws - _WorldSpaceCameraPos);
                o.uv = v.uv;
                return o;
            }
            float Hair(float x, float w, float px) { float s = max(w, px * 0.75); return exp(-x * x / (s * s)) * min(1.0, w / s + 0.25); }
            half4 frag(Varyings i) : SV_Target
            {
                float2 a = float2(atan2(i.d.x, i.d.z), atan2(i.d.y, i.d.z)) * 57.29578;       // degrees off the bore
                float r = length(a), px = max(length(ddx(a)), length(ddy(a)));
                float2 q = abs(a);
                float k = Hair(r - _Ring, 0.075, px);                                         // the ring
                float dot_ = exp(-r * r / max(0.0160, px * px * 1.2));                        // the pipper
                float x0 = _Ring * lerp(1.70, 1.22, _Lock), x1 = x0 + 0.85;
                float bx = step(x0, q.x) * step(q.x, x1), by = step(x0, q.y) * step(q.y, x1);
                float cross_ = Hair(q.y, 0.064, px) * bx + Hair(q.x, 0.064, px) * by;
                float tick = Hair(q.y, 0.050, px) * step(_Ring * 0.62, q.x) * step(q.x, _Ring * 0.90);
                // the light keeps a little of the picture from coming through beside it: without that the ring is lost on a bright planet
                float s0 = (r - _Ring) / 0.20, seam = max(exp(-s0 * s0), exp(-r * r / 0.060));
                seam = max(seam, max(exp(-q.y * q.y / 0.034) * bx, exp(-q.x * q.x / 0.034) * by));
                float2 e = min(i.uv, 1.0 - i.uv);
                float edge = smoothstep(0.0, 0.10, min(e.x, e.y));
                float glow = exp(-r * r * 0.16) * 0.020;
                half3 c = _Color.rgb * ((k + cross_ + tick * 0.7 + glow) * _Intensity) + lerp(_Color.rgb, half3(1, 1, 1), 0.35) * dot_ * _Intensity * 1.5;
                return half4(c * edge, (0.05 + 0.66 * seam) * edge);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

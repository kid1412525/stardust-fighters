// Energy bolts, drawn instanced. The instance matrix carries: translation = tail position, Z axis = direction × length,
// X axis length = width. The quad is turned to face the camera around the bolt's axis.
Shader "Star/Bolt"
{
    Properties
    {
        _Color ("Colour", Color) = (0.3, 0.7, 1, 1)
        _Core ("Core colour", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Float) = 6
        _Beam ("Energy lance (main battery)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "Bolt"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "StarCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color, _Core;
                float _Intensity, _Beam;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float fade : TEXCOORD1; float seed : TEXCOORD2; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 origin = TransformObjectToWorld(float3(0, 0, 0));
                float3 axis = TransformObjectToWorld(float3(0, 0, 1)) - origin;
                float width = length(TransformObjectToWorld(float3(1, 0, 0)) - origin);
                float3 p = origin + axis * v.positionOS.z;
                float3 toCam = _WorldSpaceCameraPos - p;
                float dist = length(toCam);
                float3 an = normalize(axis);
                float3 side = cross(an, toCam / max(dist, 1e-4));
                float sl = length(side);
                side = sl > 1e-4 ? side / sl : float3(1, 0, 0);
                // keep distant bolts at least ~1.5 px wide so the battle reads from afar
                float minW = dist * (_Beam > 0.5 ? 0.0034 : 0.0016);
                float w = max(width, minW);
                p += side * (v.positionOS.x * w);
                // looking down the barrel: fatten along the view so it does not vanish
                o.positionCS = TransformWorldToHClip(p);
                o.uv = v.uv;
                o.fade = (saturate(width / max(w, 1e-4)) * 0.6 + 0.4) * saturate(dist / max(w * 9.0, 1e-3));   // and never a white wall up close
                o.seed = frac(dot(an, float3(12.9898, 78.233, 37.719)) * 43.7585) * 40.0;       // steady for the whole flight
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                if (_Beam > 0.5)
                {
                    // a lance of energy: white-hot core, a coloured sheath that ripples as it flies, and a bright filament winding round it
                    float sx = i.uv.x * 2.0 - 1.0;
                    float v = i.uv.y;                                             // 0 tail … 1 head
                    float body = smoothstep(0.0, 0.45, v) * smoothstep(0.0, 0.035, 1.0 - v);
                    float tp = lerp(0.30, 1.0, pow(max(v, 1e-4), 0.55));
                    float t = _StarTime;
                    float rip = fnoise(float2(v * 16.0 - t * 11.0 + i.seed, 0.5)) * 0.6 + fnoise(float2(v * 47.0 - t * 23.0 + i.seed, 3.5)) * 0.4;
                    float sw = tp * (0.78 + 0.5 * rip);
                    float ax = abs(sx);
                    float sheath = exp(-ax * ax / (sw * sw) * 9.0) * 0.55 + exp(-ax * ax / (sw * sw) * 2.6) * 0.16;
                    float core = exp(-ax * ax / (tp * tp) * 60.0);
                    float ph = v * 30.0 - t * 26.0 + i.seed;
                    float fpos = sin(ph) * 0.40 * tp;
                    float fx = (sx - fpos) / 0.085;
                    float fil = exp(-fx * fx) * (0.55 + 0.45 * cos(ph));
                    float hx = (1.0 - v) / 0.05;
                    float head = exp(-hx * hx) * exp(-ax * ax * 3.0);    // the bolt's bright nose
                    half3 bc = _Color.rgb * (sheath * 0.62 + fil * 1.0 + head * 1.3) + _Core.rgb * (core * 2.2 + head * 1.0 + fil * 0.3);
                    float flick = 0.88 + 0.12 * sin(t * 61.0 + i.seed * 3.0);
                    return half4(bc * body * _Intensity * i.fade * flick, 0);
                }
                float x = abs(i.uv.x * 2.0 - 1.0);
                float y = i.uv.y;
                float ends = smoothstep(0.0, 0.10, y) * smoothstep(0.0, 0.22, 1.0 - y);
                float taper = lerp(0.55, 1.0, y);                    // slimmer tail
                float xx = x / taper;
                float glow = exp(-xx * xx * 5.0) * ends;
                float core = exp(-xx * xx * 40.0) * ends;
                half3 c = (_Color.rgb * glow + _Core.rgb * core * 1.4) * _Intensity * i.fade;
                return half4(c, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

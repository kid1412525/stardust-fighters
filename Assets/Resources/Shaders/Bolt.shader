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
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float fade : TEXCOORD1; float seed : TEXCOORD2; float2 near : TEXCOORD3; float3 ws : TEXCOORD4; };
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
                float minW = dist * (_Beam > 0.5 ? 0.0034 : 0.0022);
                float w = max(width, minW);
                // a tracer whistling past the lens is a thin line of light, not a wall
                if (_Beam < 0.5) w = min(w, max(dist * 0.019, 0.03));
                p += side * (v.positionOS.x * w);
                o.positionCS = TransformWorldToHClip(p);
                o.uv = v.uv; o.ws = p;
                o.fade = (saturate(width / max(w, 1e-4)) * 0.6 + 0.4) * saturate(dist / max(w * 9.0, 1e-3));   // and never a white wall up close
                o.near.x = _Beam > 0.5 ? saturate((w / max(dist, 1e-3) - 0.035) / 0.13) : 0.0;
                // in a telescope what flies past close by would fill the picture: the stronger the glass, the farther off it has to be to show
                o.near.y = pow(max(abs(UNITY_MATRIX_P._m11) / 1.75, 1.0), 1.7);
                o.seed = frac(dot(an, float3(12.9898, 78.233, 37.719)) * 43.7585) * 40.0;       // steady for the whole flight
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float dc = length(_WorldSpaceCameraPos - i.ws);
                if (_Beam > 0.5)
                {
                    // a lance of energy: white-hot core, a coloured sheath that ripples as it flies, and a bright filament winding round it
                    float sx = i.uv.x * 2.0 - 1.0;
                    float v = i.uv.y;                                             // 0 tail … 1 head
                    float body = smoothstep(0.0, 0.45, v) * smoothstep(0.0, 0.035, 1.0 - v);
                    float tp = lerp(0.30, 1.0, pow(max(v, 1e-4), 0.55));
                    float t = _StarTime;
                    // (what is finer than a few pixels melts into its average: a far bolt is a streak, not a string of beads)
                    float fv = fwidth(v), k1 = saturate(1.7 - fv * 16.0 * 3.2), k2 = saturate(1.7 - fv * 47.0 * 3.2), k3 = saturate(1.8 - fv * 30.0 * 0.9);
                    float rip = lerp(0.5, fnoise(float2(v * 16.0 - t * 11.0 + i.seed, 0.5)), k1) * 0.6 + lerp(0.5, fnoise(float2(v * 47.0 - t * 23.0 + i.seed, 3.5)), k2) * 0.4;
                    float sw = tp * (0.78 + 0.5 * rip);
                    float ax = abs(sx);
                    float sheath = exp(-ax * ax / (sw * sw) * 9.0) * 0.55 + exp(-ax * ax / (sw * sw) * 2.6) * 0.16;
                    float core = exp(-ax * ax / (tp * tp) * 60.0);
                    float ph = v * 30.0 - t * 26.0 + i.seed;
                    float fpos = sin(ph) * 0.40 * tp;
                    float fx = (sx - fpos) / 0.085;
                    float fil = exp(-fx * fx) * (0.55 + 0.45 * cos(ph)) * k3 + exp(-ax * ax * 9.0) * 0.22 * (1.0 - k3);
                    float hx = (1.0 - v) / 0.05;
                    float head = exp(-hx * hx) * exp(-ax * ax * 3.0);    // the bolt's bright nose
                    half3 bc = _Color.rgb * (sheath * 0.62 + fil * 1.0 + head * 1.3) + _Core.rgb * (core * 2.2 + head * 1.0 + fil * 0.3);
                    float flick = 0.88 + 0.12 * sin(t * 61.0 + i.seed * 3.0);
                    if (i.near.x > 0.001)
                    {
                        float wv = sx + 0.10 * sin(v * 34.0 - t * 19.0 + i.seed) * tp;
                        float s1 = fnoise(float2(wv * 7.0 + i.seed, v * 52.0 - t * 16.0)), s2 = fnoise(float2(wv * 17.0 - i.seed, v * 150.0 - t * 37.0));
                        float str = 0.16 + 1.5 * s1 * s1 + 0.75 * s2 * s2 * s1;
                        bc = lerp(bc, (_Color.rgb * (sheath * 1.5 + fil * 1.4) + _Core.rgb * (core * 1.1 + fil * 0.35 + head)) * str, i.near.x * 0.92);
                        flick *= lerp(1.0, 0.42, i.near.x);
                    }
                    return half4(bc * body * _Intensity * i.fade * flick * smoothstep(5.0, 34.0, dc / i.near.y), 0);
                }
                float x = abs(i.uv.x * 2.0 - 1.0);
                float y = saturate(i.uv.y) + 1e-4;
                // a comet: a hot round head, behind it a thread of light that thins out and cools to the colour of its flame
                float nose = saturate((1.0 - y) / 0.07), front = sqrt(max(1.0 - (1.0 - nose) * (1.0 - nose), 0.0));
                float ends = pow(y, 1.35) * smoothstep(0.0, 0.35, nose) * 1.45;
                float taper = lerp(0.24, 1.0, pow(y, 0.8)) * max(front, 0.05);
                float xx = x / taper;
                float glow = exp(-xx * xx * 5.0) * ends;
                float s0 = max(0.158, fwidth(i.uv.x * 2.0) * 0.75);
                float core = exp(-xx * xx / (s0 * s0)) * (0.158 / s0) * ends * (0.25 + 1.15 * y * y);
                half3 c = (_Color.rgb * glow + _Core.rgb * core * 1.4) * _Intensity * i.fade * smoothstep(4.0, 22.0, dc / i.near.y);
                return half4(c, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

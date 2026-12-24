// Capital-ship shield shell: invisible until struck. Up to 8 recent hits ripple across its honeycomb.
Shader "Star/Shield"
{
    Properties
    {
        _Color ("Colour", Color) = (0.3, 0.7, 1, 1)
        _Intensity ("Intensity", Float) = 3
        _Idle ("Idle glow", Float) = 0
        _Life ("Still up", Float) = 1
        _Break ("Coming apart (0 to 1, below 0: whole)", Float) = -1
        _BreakDir ("... from here", Vector) = (0, 1, 0, 0)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull (front = seen from inside)", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+5" }
        Pass
        {
            Name "Shield"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "StarCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity, _Idle, _Cull, _Life, _Break;
                float4 _BreakDir;
            CBUFFER_END
            float4 _Hits[8];            // xyz = unit direction in object space, w = age (seconds; < 0 = unused)
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dirOS : TEXCOORD0; half3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.dirOS = v.positionOS.xyz;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dirOS);
                float amount = 0.0, near = 0.0;
                bool inside = _Cull < 1.5;
                float spot = inside ? 95.0 : 70.0, band = inside ? 0.026 : 0.030;
                float3 sc = float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21), length(UNITY_MATRIX_M._m02_m12_m22));       // half-axes (m)
                for (int k = 0; k < 8; k++)
                {
                    float age = _Hits[k].w;
                    if (age < 0.0 || age > 1.6) continue;
                    // distance over the shell itself, so that a ripple spreads as a circle on the long hull
                    float q = length((d - _Hits[k].xyz) * sc) / sc.z;
                    float life = 1.0 - age / 1.6;
                    float blob = exp(-q * q * spot) * life * life;
                    float wave = exp(-pow((q - (inside ? age * 0.85 : 0.36 * (1.0 - exp(-age * 2.6)))) / band, 2.0)) * life * (inside ? 1.0 : life * life);     // (a blow stirs the shell round about, not from end to end)
                    amount += blob * 1.6 + wave * (inside ? 0.45 * life : 0.42 * life);
                    near = max(near, blob);
                }
                amount /= 1.0 + (inside ? 1.6 : 1.9) * amount;     // under heavy fire the shell gleams, it does not turn into an egg of light that hides the ship
                half3 V = normalize(GetWorldSpaceViewDir(i.positionWS));
                half fr = inside ? 0.0 : pow(1.0 - saturate(dot(normalize(i.normalWS), V)), 2.5);
                amount = inside ? amount * 0.20 : amount + _Idle * (0.15 + fr);            // from the bridge: a mark where the blow falls and a thin ripple running off
                amount *= _Life;
                // someone who flies past close by sees a thin film with fine threads in it, not a wall of light
                float off = inside ? 1.0 : smoothstep(0.04, 0.95, distance(_WorldSpaceCameraPos, i.positionWS) / sc.z);
                amount *= lerp(0.30, 1.0, off);
                float thread = inside ? 0.017 : lerp(0.010, 0.018, off);              // (nor does the captain: hair lines across the windows, the battle shows between them)
                if (amount < 0.002 && _Break < 0.0) discard;
                // honeycomb laid on from the side, from above and from the ends, measured in metres: the cells keep their shape all over the hull
                float3 pm = d * sc, aw = pow(abs(normalize(d / sc)), 8.0);
                aw /= aw.x + aw.y + aw.z;
                float cell = inside ? sc.z * 0.022 : sc.z * 0.040;
                float3 fw = fwidth(pm) / cell;
                float2 hx = StarHex(pm.zy / cell), hy = StarHex(pm.xz / cell + 7.3), hz = StarHex(pm.xy / cell + 3.1);
                float lines = StarHexLine(hx, thread, max(fw.z, fw.y)) * aw.x + StarHexLine(hy, thread, max(fw.x, fw.z)) * aw.y + StarHexLine(hz, thread, max(fw.x, fw.y)) * aw.z;
                float rnd = hx.y * aw.x + hy.y * aw.y + hz.y * aw.z;                 // no two cells light up alike
                if (_Break >= 0.0)
                {
                    // the generator is gone: from there outward the cells flare up, flutter and go out one by one
                    float away = length((d - _BreakDir.xyz) * sc) / (sc.z * 2.0);
                    float t = _Break * 1.15 - away * 0.62 - rnd * 0.30;                 // < 0: still whole
                    float alive = 1.0 - smoothstep(0.0, 0.10, t);
                    float flare = exp(-pow((t + 0.03) / 0.055, 2.0));
                    float flut = 0.55 + 0.45 * sin(_StarTime * 70.0 + rnd * 40.0);
                    float glow = alive * 0.16 * flut * saturate(1.0 - _Break * 0.6) + flare * 1.1;
                    if (glow < 0.004) discard;
                    half3 cb = _Color.rgb * glow * (0.10 + lines * 1.5 + rnd * 0.22 + fr * 0.5) + half3(1, 1, 1) * flare * lines * 0.5;
                    return half4(cb * (_Intensity * (inside ? 0.35 : 1.0)), 0);
                }
                half3 c = _Color.rgb * amount * ((inside ? 0.10 : 0.15) * (0.25 + 1.5 * rnd * rnd) + lines * (inside ? 1.15 : lerp(0.22, 1.35, saturate(near * 2.6))) * (0.45 + 0.85 * rnd) + fr * 0.8) * _Intensity;
                return half4(c, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

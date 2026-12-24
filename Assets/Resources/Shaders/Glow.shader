// Unlit HDR colour: glowing model parts (vertex colours), engine flames, shield shells.
Shader "Star/Glow"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 0.8, 0.4, 1)
        _Core ("Core colour", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Float) = 3
        _Power ("Power (per object)", Float) = 1
        _Shape ("Shape", Float) = 0     // 0 mesh (vertex colour), 1 the jet of an engine (Mats.Jet), 2 fresnel shell, 3 window glass, 4 running deck lamps, 5 counting signal lamps, 6 lights of a capital ship (_Core.x: half her length)
        [HideInInspector] _ClipZ ("Broken in two at z", Float) = 0
        [HideInInspector] _ClipSign ("Which half (-1, 1; 0 whole)", Float) = 0
        [HideInInspector] _Hit0 ("Hit 0", Vector) = (0,0,0,0)
        [HideInInspector] _Hit1 ("Hit 1", Vector) = (0,0,0,0)
        [HideInInspector] _Hit2 ("Hit 2", Vector) = (0,0,0,0)
        [HideInInspector] _Hit3 ("Hit 3", Vector) = (0,0,0,0)
        [HideInInspector] _Hit4 ("Hit 4", Vector) = (0,0,0,0)
        [HideInInspector] _Hit5 ("Hit 5", Vector) = (0,0,0,0)
        [HideInInspector] _Hit6 ("Hit 6", Vector) = (0,0,0,0)
        [HideInInspector] _Hit7 ("Hit 7", Vector) = (0,0,0,0)
        [Enum(UnityEngine.Rendering.BlendMode)] _Src ("Src", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _Dst ("Dst", Float) = 0
        [Enum(Off,0,On,1)] _ZWrite ("ZWrite", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("ZTest", Float) = 4
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "Glow"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_Src] [_Dst]
            ZWrite [_ZWrite] ZTest [_ZTest] Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "StarCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color, _Core;
                float _Intensity, _Power, _Shape, _Src, _Dst, _ZWrite, _Cull, _ZTest, _ClipZ, _ClipSign;
                float4 _Hit0, _Hit1, _Hit2, _Hit3, _Hit4, _Hit5, _Hit6, _Hit7;      // where shells have struck the ship (Hull.shader): no lamp is left there
            CBUFFER_END
            float _StarNaN;
            float _StarNoDepth;                                       // (the mirror's little camera makes no depth picture)
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; half3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; float3 positionOS : TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.color = v.color;
                o.uv = v.uv;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionOS = v.positionOS.xyz;
                if (_Shape > 5.5)
                {
                    float4 hp[8] = { _Hit0, _Hit1, _Hit2, _Hit3, _Hit4, _Hit5, _Hit6, _Hit7 };
                    bool gone = false;
                    for (int k = 0; k < 8; k++) { float3 d = v.positionOS.xyz - hp[k].xyz; float r = hp[k].w * 0.95; gone = gone || (r > 0.01 && dot(d, d) < r * r); }
                    if (gone) o.positionCS = float4(_StarNaN, _StarNaN, _StarNaN, _StarNaN);
                }
                return o;
            }
            float Hairlines(float2 uv, float2 toSun)
            {
                float s = 0.0, fw = fwidth(uv.x);
                for (int k = 0; k < 3; k++)
                {
                    float2 g = uv * (26.0 + 15.0 * k) + k * 7.31, c = floor(g), f = frac(g) - 0.5;
                    float an = fhash(c + 3.1 * k) * 6.2832, sn, cs;
                    sincos(an, sn, cs);
                    float2 r = f - (float2(fhash(c + 1.7), fhash(c + 9.2)) - 0.5) * 0.5;
                    float al = r.x * cs + r.y * sn, ac = -r.x * sn + r.y * cs;
                    ac += al * al * 0.5 * (fhash(c + 5.5) - 0.5);                                // a little curved
                    float len = 0.14 + 0.32 * fhash(c + 4.4), w = max(0.006, fw * (26.0 + 15.0 * k) * 0.8);
                    float across = saturate(1.0 - abs(toSun.x * cs + toSun.y * sn));
                    s += exp(-ac * ac / (w * w)) * (0.006 / w) * smoothstep(len, len * 0.4, abs(al)) * pow(across, 7.0) * (0.4 + 0.9 * fhash(c + 6.6));
                }
                return s;
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                int shape = (int)(_Shape + 0.5);
                half3 V = normalize(GetWorldSpaceViewDir(i.positionWS));
                half3 N = normalize(i.normalWS);
                if (shape == 0)
                {
                    half3 vc = pow(abs(i.color.rgb), 2.2);
                    return half4(vc * _Color.rgb * (_Intensity * _Power), 1);
                }
                if (shape == 6)
                {
                    // light panels let into the hull, one beside the other; the row fades out toward bow and stern, each panel has its own age
                    clip((i.positionOS.z - _ClipZ) * _ClipSign - 5.0 * abs(_ClipSign));                // a ship broken in two: each half has only its own lamps, and none at the torn edge
                    half3 vc = pow(abs(i.color.rgb), 2.2);
                    float z = i.positionOS.z / 7.0, fz = frac(z), aa = fwidth(z);
                    float dead = 1.0;                                                    // near a breach the panels are out, or flicker
                    float4 hp[8] = { _Hit0, _Hit1, _Hit2, _Hit3, _Hit4, _Hit5, _Hit6, _Hit7 };
                    float3 cell = float3(i.positionOS.xy, (floor(z) + 0.5) * 7.0);
                    for (int k = 0; k < 8; k++)
                    {
                        if (hp[k].w < 0.01) continue;
                        float by = length(cell - hp[k].xyz) / hp[k].w + (fhash(float2(floor(z), k + 0.5)) - 0.5) * 0.7;
                        dead = min(dead, by < 1.55 ? 0.02 : by < 2.1 ? 0.25 + 0.75 * step(0.55, fhash(float2(floor(z), floor(_StarTime * 9.0)))) : 1.0);
                    }
                    float gap = lerp(smoothstep(0.03, 0.03 + max(aa, 0.02), min(fz, 1.0 - fz)), 0.93, saturate(aa * 3.0));
                    float ends = 1.0 - smoothstep(0.55, 0.96, abs(i.positionOS.z) / max(_Core.x, 1.0));
                    float own = lerp(0.72 + 0.56 * fhash(float2(floor(z), 3.7)), 1.0, saturate(aa * 2.0));
                    if (min(i.color.r, min(i.color.g, i.color.b)) > 0.5) { gap = 0.80; own = 1.0; }          // scuttles and lamps (pale) are whole: only the coloured band is made of panels
                    float side = saturate(0.55 + 0.75 * abs(dot(N, V)));
                    return half4(vc * _Color.rgb * (dead * gap * own * side * lerp(0.35, 1.0, ends) * _Intensity * _Power), 1);
                }
                if (shape == 4)
                {
                    // guide lamps of the launch hall: a wave of light runs along them toward the mouth
                    return half4(_Color.rgb * (StarBayWave(mul(_StarBayM, float4(i.positionWS, 1.0)).z) * _Intensity * _Power), 1);
                }
                if (shape == 5)
                {
                    // signal lamps over the track: three on each side, lit one after the other from the outside in, then all green
                    float k = 2.0 - round((abs(i.positionOS.x) - 3.5) / 0.85);
                    half on = max(smoothstep(k * 0.30 + 0.04, k * 0.30 + 0.09, _StarBayB.y), 0.03);
                    return half4(StarBaySignal() * (on * _Intensity * _Power), 1);
                }
                if (shape == 1)
                {
                    // the jet of an engine: the ray is followed through it. In its own space the nozzle's mouth lies at z = 0 with radius 1, the end at z = -1
                    float3 way = i.positionWS - _WorldSpaceCameraPos;
                    float go = length(way); way /= go;
                    float3 d = TransformWorldToObjectDir(way, false), p = i.positionOS;
                    if (_Cull > 0.5 && _Cull < 1.5) { go = 0; p = TransformWorldToObject(_WorldSpaceCameraPos); }                  // the eye is in the flame: its far wall is drawn, and the way begins at the eye
                    float rad = length(mul((float3x3)UNITY_MATRIX_M, float3(1, 0, 0))), lng = length(mul((float3x3)UNITY_MATRIX_M, float3(0, 0, 1))) / rad;      // radius in metres, length in radii
                    float qa = dot(d.xy, d.xy), qb = dot(p.xy, d.xy), qc = dot(p.xy, p.xy) - 3.06;
                    float reach = qa > 1e-10 ? (sqrt(max(qb * qb - qa * qc, 0.0)) - qb) / qa : 1e6;
                    if (abs(d.z) > 1e-8) reach = min(reach, ((d.z < 0.0 ? -1.0 : 0.03) - p.z) / d.z);
                    float eye = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.positionCS)), _ZBufferParams);
                    if (_StarNoDepth < 0.5) reach = min(reach, eye / max(dot(way, -UNITY_MATRIX_V[2].xyz), 0.05) - go);            // no further than the first solid thing
                    if (reach <= 0.0) return 0;
                    const int STEPS = 18;
                    float ds = reach / STEPS, hot = 0, veil = 0;
                    p += d * (ds * (0.2 + 0.6 * InterleavedGradientNoise(i.positionCS.xy, 0)));
                    for (int n = 0; n < STEPS; n++)
                    {
                        float u = saturate(-p.z), r2 = dot(p.xy, p.xy), q = u * lng;
                        float beat = 0.5 + 0.5 * cos(q * 3.3 - 0.7);                                                               // shock diamonds: the jet swells and pinches
                        float w = (0.28 + 0.11 * beat) * (1.0 - 0.60 * u), v = 0.62 + 0.44 * (1.0 - exp(-0.6 * q)) - 0.22 * u, edge = saturate(1.0 - r2 / 3.06);
                        hot += exp(-r2 / (w * w) - u * 2.6) * (0.34 + 1.15 * beat * beat * beat * exp(-q * 0.40)) * saturate((1.0 - u) * 5.0);
                        veil += exp(-r2 / (v * v) - u * 1.7) * (1.0 - u) * (1.0 - u) * edge * edge * (0.50 + fnoise3(float3(p.xy * 2.6, q * 0.8 - _StarTime * 15.0)));
                        p += d * ds;
                    }
                    float k = ds / rad * _Intensity * _Power;
                    return half4(min(_Core.rgb * (hot * k * 0.36) + _Color.rgb * (veil * k * 0.20), 40.0), 0);
                }
                if (shape == 3)
                {
                    // a pane seen from inside: sheen at a glancing angle, dust and fine scratches that only show against the light
                    half fr = pow(1.0 - saturate(abs(dot(N, V))), 3.0);
                    float3 q = i.positionOS;
                    float2 uv = q.xy + q.zz * float2(0.83, 0.61);
                    float dust = smoothstep(0.35, 0.80, ffbm(uv * 5.0));
                    float3 ts = TransformWorldToObjectDir(_StarSunDir.xyz + V, false);              // from here toward where the sun stands behind the glass
                    float2 ts2 = ts.xy + ts.zz * float2(0.83, 0.61);
                    float sc = Hairlines(uv, ts2 / max(length(ts2), 1e-3));
                    float toSun = saturate(dot(-V, _StarSunDir.xyz));
                    half3 sun = _StarSunCol.rgb * (pow(toSun, 9.0) * (0.004 + 0.018 * dust + 0.42 * sc) + pow(toSun, 60.0) * 0.07);
                    half3 sheen = (_Color.rgb * _StarAmbSky.rgb * 5.0 + _StarFillCol.rgb * 0.5) * (fr * 0.9 + 0.012 * dust + 0.05 * sc);
                    return half4((sun + sheen) * _Power, 0);
                }
                {
                    half fr = pow(1.0 - saturate(abs(dot(N, V))), 2.0);
                    return half4(_Color.rgb * fr * (_Intensity * _Power), 0);
                }
            }
            ENDHLSL
        }
    }
    FallBack Off
}

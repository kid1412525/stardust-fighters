// Backdrop planet (kept at a fixed direction from the camera), its atmosphere halo and its ring.
Shader "Star/Planet"
{
    Properties
    {
        _Mode ("Mode", Float) = 0          // 0 surface, 1 atmosphere halo, 2 ring
        _SpotDir ("Spot dir (w = on)", Vector) = (0,0,1,0)
        _Type ("Type", Float) = 0          // 0 gas giant, 1 rocky/ice, 2 living world
        _ColA ("Colour A", Color) = (0.8, 0.7, 0.5, 1)
        _ColB ("Colour B", Color) = (0.6, 0.45, 0.3, 1)
        _ColC ("Colour C", Color) = (0.9, 0.85, 0.75, 1)
        _Atmo ("Atmosphere", Color) = (0.5, 0.7, 1, 1)
        _Bands ("Bands", Float) = 9
        _Seed ("Seed", Float) = 0
        _Center ("Planet centre (world)", Vector) = (0,0,0,0)
        _Radius ("Planet radius (world)", Float) = 1
        _RingIn ("Ring inner (0..1)", Float) = 0.55
        [Enum(Off,0,On,1)] _ZW ("ZWrite", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Background" "RenderPipeline" = "UniversalPipeline" "Queue" = "Background+2" }
        Pass
        {
            Name "Planet"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite [_ZW] ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "StarCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _ColA, _ColB, _ColC, _Atmo;
                float4 _Center;
                float _Mode, _Type, _Bands, _Seed, _Radius, _RingIn, _ZW;
                float4 _SpotDir;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; float3 positionOS : TEXCOORD2; float2 uv : TEXCOORD3; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionOS = v.positionOS.xyz;
                o.uv = v.uv;
                return o;
            }
            half4 frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                int mode = (int)(_Mode + 0.5);
                float3 L = _StarSunDir.xyz;
                half3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                half3 N = normalize(i.normalWS);
                bool front = IS_FRONT_VFACE(face, true, false);
                if (mode == 0)
                {
                    if (!front) discard;
                    float3 p = normalize(i.positionOS);
                    int type = (int)(_Type + 0.5);
                    half3 alb;
                    half spec = 0;
                    half lights = 0;
                    if (type == 0)
                    {
                        float turb = ffbm3(p * float3(2.0, 7.0, 2.0) + _Seed);
                        float b = p.y * _Bands + (turb - 0.5) * 2.2 + ffbm3(p * 9.0 + _Seed) * 0.5;
                        float s = sin(b) * 0.5 + 0.5;
                        float s2 = sin(b * 2.7 + 1.3) * 0.5 + 0.5;
                        alb = lerp(_ColA.rgb, _ColB.rgb, smoothstep(0.25, 0.75, s));
                        alb = lerp(alb, _ColC.rgb, smoothstep(0.6, 0.95, s2) * 0.6);
                        float storm = smoothstep(0.72, 0.8, fnoise3(p * float3(3.0, 9.0, 3.0) + _Seed * 2.0));
                        alb = lerp(alb, _ColC.rgb * 1.1, storm * 0.5);
                        if (_SpotDir.w > 0.5)
                        {
                            float3 dlt = p - _SpotDir.xyz; dlt.y *= 2.1;
                            float sd = length(dlt) + (ffbm3(p * 16.0 + _Seed) - 0.5) * 0.05;
                            float sm = smoothstep(0.21, 0.13, sd);
                            float swirl = sin(sd * 70.0 + atan2(dlt.y, dlt.x) * 2.0) * 0.5 + 0.5;
                            half3 red = lerp(half3(0.70, 0.27, 0.15), half3(0.86, 0.46, 0.28), swirl * 0.5 + smoothstep(0.08, 0.0, sd) * 0.4);
                            alb = lerp(alb, red, sm * 0.92);
                            alb = lerp(alb, _ColC.rgb, smoothstep(0.035, 0.0, abs(sd - 0.215)) * 0.45);
                        }
                    }
                    else if (type == 1)
                    {
                        float h = ffbm3(p * 3.2 + _Seed) * 0.65 + ffbm3(p * 11.0 + _Seed) * 0.35;
                        alb = lerp(_ColB.rgb, _ColA.rgb, smoothstep(0.35, 0.62, h));
                        alb = lerp(alb, _ColC.rgb, smoothstep(0.62, 0.72, h));
                        float cr = fnoise3(p * 24.0 + _Seed);
                        alb *= 0.8 + 0.4 * cr;
                    }
                    else
                    {
                        float h = ffbm3(p * 2.6 + _Seed) * 0.7 + ffbm3(p * 9.0 + _Seed) * 0.3;
                        float land = smoothstep(0.50, 0.54, h);
                        half3 sea = lerp(_ColB.rgb * 0.5, _ColB.rgb, smoothstep(0.3, 0.5, h));
                        half3 ground = lerp(_ColA.rgb, _ColC.rgb, smoothstep(0.56, 0.75, h + abs(p.y) * 0.25));
                        alb = lerp(sea, ground, land);
                        spec = 1.0 - land;
                        float cl = ffbm3(p * 4.0 + float3(_Seed * 3.0, _StarTime * 0.002, 0)) * 0.6 + ffbm3(p * 13.0 + _Seed) * 0.4;
                        float clouds = smoothstep(0.50, 0.68, cl);
                        alb = lerp(alb, half3(0.95, 0.96, 1.0), clouds * 0.9);
                        spec *= 1.0 - clouds;
                        lights = land * (1.0 - clouds) * step(0.72, fnoise3(p * 60.0)) * smoothstep(0.5, 0.56, fnoise3(p * 7.0 + 3.0));
                    }
                    half ndl = dot(N, L);
                    half day = smoothstep(-0.08, 0.3, ndl);
                    half3 col = alb * _StarSunCol.rgb * day * 0.64;
                    half3 H = normalize(L + V);
                    col += _StarSunCol.rgb * pow(saturate(dot(N, H)), 60.0) * spec * 0.8 * day;
                    col += half3(1.0, 0.8, 0.5) * lights * (1.0 - day) * 1.6;
                    half fr = pow(1.0 - saturate(dot(N, V)), 3.0);
                    col += _Atmo.rgb * fr * smoothstep(-0.35, 0.35, ndl) * 0.75;
                    col += alb * _StarAmbSky.rgb * 0.25;
                    return half4(col, 1);
                }
                if (mode == 1)
                {
                    if (!front) discard;
                    // halo shell (1.07 × planet): glow hugging the limb on the sunlit side
                    half facing = saturate(dot(N, V));
                    half g = smoothstep(0.0, 0.36, facing);
                    g = g * g * (1.0 - smoothstep(0.36, 0.55, facing) * 0.6);
                    half ndl = dot(N, L);
                    half lit = smoothstep(-0.4, 0.5, ndl);
                    return half4(_Atmo.rgb * g * lit * 0.9, 0);
                }
                {
                    // ring: uv 0..1 across the quad
                    float2 q = i.uv * 2.0 - 1.0;
                    float r = length(q);
                    if (r > 1.0 || r < _RingIn) discard;
                    float t = (r - _RingIn) / (1.0 - _RingIn);
                    float bands = fnoise(float2(t * 38.0 + _Seed, 0.5)) * 0.6 + fnoise(float2(t * 130.0 + _Seed, 1.5)) * 0.4;
                    float gaps = smoothstep(0.03, 0.06, abs(t - 0.62)) * smoothstep(0.0, 0.05, t) * smoothstep(0.0, 0.05, 1.0 - t);
                    float a = saturate(0.25 + bands * 0.9) * gaps;
                    half3 c = lerp(_ColB.rgb, _ColC.rgb, bands);
                    // shadow of the planet on the ring
                    float3 toC = _Center.xyz - i.positionWS;
                    float tt = dot(toC, L);
                    float dd = length(toC - L * tt);
                    float sh = (tt > 0.0) ? smoothstep(_Radius * 0.97, _Radius * 1.03, dd) : 1.0;
                    float litR = 0.30 + 0.70 * abs(dot(N, L));
                    half3 col = c * _StarSunCol.rgb * litR * (0.06 + 0.94 * sh) * 0.62;
                    return half4(col * a, a);
                }
            }
            ENDHLSL
        }
    }
    FallBack Off
}

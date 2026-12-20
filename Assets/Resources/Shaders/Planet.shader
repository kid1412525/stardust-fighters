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
        _RingN ("Ring plane normal (w = has ring)", Vector) = (0,1,0,0)
        _RingOut ("Ring outer radius (world)", Float) = 1
        _HaloK ("Halo shell thickness (radii)", Float) = 0.1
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
                float _Mode, _Type, _Bands, _Seed, _Radius, _RingIn, _ZW, _RingOut, _HaloK;
                float4 _SpotDir, _RingN;
            CBUFFER_END

            // ring opacity across its width (t: 0 inner edge … 1 outer edge)
            float RingBands(float t, out float bands)
            {
                bands = fnoise(float2(t * 38.0 + _Seed, 0.5)) * 0.5 + fnoise(float2(t * 130.0 + _Seed, 1.5)) * 0.32 + fnoise(float2(t * 410.0 + _Seed, 2.5)) * 0.18;
                float gaps = smoothstep(0.03, 0.06, abs(t - 0.62)) * smoothstep(0.004, 0.012, abs(t - 0.33)) * smoothstep(0.0, 0.05, t) * smoothstep(0.0, 0.05, 1.0 - t);
                return saturate(0.22 + bands * 0.95) * gaps;
            }

            // surface height used for relief shading: 0 gas cloud tops, 1 rock, 2 clouds over land
            float Height(float3 p, int type)
            {
                float h;
                if (type == 0)
                {
                    float turb = ffbm3(p * float3(2.0, 7.0, 2.0) + _Seed);
                    float b = p.y * _Bands + (turb - 0.5) * 2.2;
                    h = sin(b) * 0.25 + ffbm3(p * float3(7.0, 22.0, 7.0) + _Seed * 1.7) * 0.9;
                }
                else if (type == 1) h = ffbm3(p * 3.2 + _Seed) * 0.65 + ffbm3(p * 11.0 + _Seed) * 0.35 + fnoise3(p * 24.0 + _Seed) * 0.10;
                else
                {
                    float cl = ffbm3(p * 4.0 + float3(_Seed * 3.0, _StarTime * 0.002, 0)) * 0.6 + ffbm3(p * 13.0 + _Seed) * 0.4;
                    h = smoothstep(0.50, 0.68, cl);
                }
                return h;
            }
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
                    half ndv = saturate(dot(N, V));
                    half air = saturate(dot(_Atmo.rgb, half3(1, 1, 1)) * 1.2);         // airless worlds have a hard terminator
                    half day = smoothstep(lerp(-0.02, -0.12, air), lerp(0.16, 0.34, air), ndl);
                    // relief: the height field shaded by the slope toward the sun (cloud decks, crater rims, ridges)
                    float3 Lo = normalize(mul((float3x3)unity_WorldToObject, L));
                    float3 Lt = Lo - p * dot(Lo, p);
                    float ltl = length(Lt);
                    half relief = 1.0;
                    if (ltl > 1e-3)
                    {
                        float eps = type == 1 ? 0.012 : 0.02;
                        float h0 = Height(p, type), h1 = Height(normalize(p + Lt / ltl * eps), type);
                        float slopeK = type == 1 ? 3.4 : type == 0 ? 1.5 : 2.2;
                        // low sun exaggerates every bump: strongest near the terminator
                        relief = saturate(1.0 + (h0 - h1) * slopeK * (0.35 + 1.5 * (1.0 - saturate(ndl))) * ltl);
                    }
                    // the planet's shadow side of the ring falls across the cloud tops
                    half ringSh = 1.0;
                    if (_RingN.w > 0.5)
                    {
                        float dn = dot(L, _RingN.xyz);
                        if (abs(dn) > 1e-4)
                        {
                            float tt = dot(_Center.xyz - i.positionWS, _RingN.xyz) / dn;
                            if (tt > 0.0)
                            {
                                float rr = length(i.positionWS + L * tt - _Center.xyz) / _RingOut;
                                if (rr < 1.0 && rr > _RingIn)
                                {
                                    float rb;
                                    ringSh = 1.0 - RingBands((rr - _RingIn) / (1.0 - _RingIn), rb) * 0.82;
                                }
                            }
                        }
                    }
                    // sunlight reddens where it crosses the air at a low angle
                    half3 sunTint = lerp(half3(1, 1, 1), half3(1.0, 0.50, 0.24), air * (1.0 - smoothstep(-0.05, 0.42, ndl)) * 0.85);
                    half limbDark = type == 0 ? 0.62 + 0.38 * pow(ndv, 0.55) : 0.86 + 0.14 * ndv;
                    half3 col = alb * _StarSunCol.rgb * sunTint * (day * relief * ringSh * limbDark * 0.64);
                    half3 H = normalize(L + V);
                    col += _StarSunCol.rgb * pow(saturate(dot(N, H)), 60.0) * spec * 0.8 * day;
                    col += half3(1.0, 0.8, 0.5) * lights * (1.0 - day) * 1.6;
                    // air: thickens toward the limb, glows a little past the terminator
                    half fr = pow(1.0 - ndv, 3.0);
                    half hazeK = pow(1.0 - ndv, 1.7) * air;
                    half3 airCol = _Atmo.rgb * sunTint * _StarSunCol.rgb;
                    col = lerp(col, airCol * day * 0.30, hazeK * 0.55);
                    col += _Atmo.rgb * sunTint * fr * smoothstep(-0.35, 0.35, ndl) * 0.75;
                    col += alb * _StarAmbSky.rgb * 0.25 * (0.6 + 0.4 * relief);
                    return half4(col, 1);
                }
                if (mode == 1)
                {
                    if (!front) discard;
                    // halo shell: air seen edge-on. Density falls off with the height at which the line of sight passes the planet.
                    float3 rd = -V;
                    float3 oc = _Center.xyz - _WorldSpaceCameraPos;
                    float tca = dot(oc, rd);
                    float bq = sqrt(max(dot(oc, oc) - tca * tca, 0.0));
                    float h = saturate((bq - _Radius) / (_Radius * _HaloK));
                    float dens = exp(-h * 4.6) * (1.0 - h) * (1.0 - h);
                    float3 pn = normalize(_WorldSpaceCameraPos + rd * tca - _Center.xyz);      // where the sight line grazes
                    half sunAmt = dot(pn, L);
                    half lit = smoothstep(-0.30, 0.25, sunAmt);
                    half3 tint = lerp(half3(1.0, 0.46, 0.20), half3(1, 1, 1), smoothstep(-0.12, 0.45, sunAmt));
                    half fwd = pow(saturate(dot(rd, L)), 6.0);                                  // looking past the limb toward the sun
                    half3 c = _Atmo.rgb * tint * dens * (lit * 1.15 + fwd * lit * 2.4);
                    c += _Atmo.rgb * half3(1.0, 0.5, 0.25) * dens * fwd * (1.0 - lit) * 0.5;
                    return half4(c * saturate(_StarSunCol.rgb * 0.5 + 0.25), 0);
                }
                {
                    // ring: uv 0..1 across the quad
                    float2 q = i.uv * 2.0 - 1.0;
                    float r = length(q);
                    if (r > 1.0 || r < _RingIn) discard;
                    float t = (r - _RingIn) / (1.0 - _RingIn);
                    float bands;
                    float a = RingBands(t, bands);
                    half3 c = lerp(_ColB.rgb, _ColC.rgb, bands);
                    // shadow of the planet on the ring
                    float3 toC = _Center.xyz - i.positionWS;
                    float tt = dot(toC, L);
                    float dd = length(toC - L * tt);
                    float sh = (tt > 0.0) ? smoothstep(_Radius * 0.965, _Radius * 1.035, dd) : 1.0;
                    float nl = dot(N, L), nv = dot(N, V);
                    half3 col;
                    if (nl * nv > 0.0)
                    {
                        // sunlit face: brightest where the ice is densest, with a glint back toward the sun
                        float back = pow(saturate(dot(-V, -L) * 0.5 + 0.5), 4.0);
                        col = c * (0.30 + 0.70 * abs(nl)) * (0.85 + 0.35 * back);
                    }
                    else
                    {
                        // seen from the dark side: light leaks through the thin parts, the dense bands go dark
                        float fwd = pow(saturate(dot(-V, L)), 3.0);
                        col = c * lerp(0.78, 0.30, a) * (0.62 + 0.9 * fwd);
                    }
                    col *= _StarSunCol.rgb * (0.05 + 0.95 * sh) * 0.62;
                    // planet-shine fills the shadowed arc
                    col += c * _ColA.rgb * 0.025 * (1.0 - sh);
                    return half4(col * a, a);
                }
            }
            ENDHLSL
        }
    }
    FallBack Off
}

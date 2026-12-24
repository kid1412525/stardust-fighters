// Deep space: stars, a volumetric nebula, a galactic band and the sun. Drawn on a cube that follows the camera, pushed to the far plane.
// The nebula is ray-marched through 3D noise once per battlefield (pass 1, one cube face per frame, see Gfx.BakeFace) with
// self-shadowing toward the sun and dark dust in front of bright gas; the sky pass only looks it up and adds stars and the sun.
Shader "Star/Sky"
{
    Properties
    {
        _NebA ("Nebula A", Color) = (0.1, 0.2, 0.6, 1)
        _NebB ("Nebula B", Color) = (0.6, 0.15, 0.5, 1)
        _NebC ("Nebula C", Color) = (0.9, 0.5, 0.2, 1)
        _NebScale ("Nebula scale", Float) = 1.6
        _NebAmount ("Nebula amount", Float) = 1
        _BandAxis ("Galactic pole", Vector) = (0.3, 0.9, 0.2, 0)
        _BandCol ("Band colour", Color) = (0.5, 0.55, 0.7, 1)
        _StarAmt ("Star amount", Float) = 1
        _Seed ("Seed", Vector) = (0, 0, 0, 0)
        _SunSize ("Sun size", Float) = 1
        _NebDir ("Where the clouds lie (xyz), how much of them only there (w)", Vector) = (0, 0, 1, 0)
        _Zodi ("Sunlit dust in the plane of the planets (xyz = its pole, w = brightness)", Vector) = (0, 1, 0, 0)
        _NebFade ("Nebula fade-in", Float) = 0
        _NebSteps ("Bake steps", Float) = 20
        _Face ("Bake face", Float) = 0
        _Debug ("Debug cube check", Float) = 0
        [NoScaleOffset] _NebCube ("Baked nebula", Cube) = "black" {}
        [NoScaleOffset] _Milky ("Milky Way panorama (celestial)", 2D) = "black" {}
        _MilkyK ("Milky Way brightness", Float) = 0
        _MwX ("To the panorama's axes, x", Vector) = (1,0,0,0)
        _MwY ("y", Vector) = (0,1,0,0)
        _MwZ ("z", Vector) = (0,0,1,0)
    }
    SubShader
    {
        Tags { "RenderType" = "Background" "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" }
        HLSLINCLUDE
        #include "StarCommon.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _NebA, _NebB, _NebC, _BandCol;
            float4 _BandAxis, _Seed, _MwX, _MwY, _MwZ, _NebDir, _Zodi;
            float _MilkyK;
            float _NebScale, _NebAmount, _StarAmt, _SunSize, _NebFade, _NebSteps, _Face, _Debug;
        CBUFFER_END
        TEXTURECUBE(_NebCube); SAMPLER(sampler_NebCube);
        TEXTURE2D(_Milky); SAMPLER(sampler_Milky);

        // NASA's Deep Star Maps panorama of the real galaxy, turned to where this battlefield wants it
        half3 MilkyWay(float3 d)
        {
            float3 m = float3(dot(_MwX.xyz, d), dot(_MwY.xyz, d), dot(_MwZ.xyz, d));
            float2 uv = float2(atan2(m.x, m.z) * 0.15915494 + 0.5, asin(clamp(m.y, -1.0, 1.0)) * 0.31830989 + 0.5);
            half3 c = SAMPLE_TEXTURE2D_LOD(_Milky, sampler_Milky, uv, 0).rgb;
            c = max(0.0, c - 0.026);
            half l = dot(c, half3(0.3, 0.55, 0.15));
            c = max(0.0, lerp(half3(l, l, l), c, 1.25));
            return c * (l / (l + 0.055));                                            // (the wide pale veil round the galaxy goes, the clouds and lanes stay)
        }
        ENDHLSL

        Pass
        {
            Name "Sky"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 d = v.positionOS.xyz;
                float4 cs = TransformWorldToHClip(_WorldSpaceCameraPos + d * 100.0);
            #if UNITY_REVERSED_Z
                cs.z = cs.w * 1e-6;
            #else
                cs.z = cs.w * 0.999999;
            #endif
                o.positionCS = cs;
                o.dir = d;
                return o;
            }

            // warm to cool, the way real star fields look
            half3 StarTint(float h)
            {
                half3 c = lerp(half3(1.0, 0.62, 0.40), half3(1.0, 0.86, 0.68), smoothstep(0.0, 0.22, h));
                c = lerp(c, half3(1.0, 0.97, 0.94), smoothstep(0.22, 0.5, h));
                return lerp(c, half3(0.70, 0.82, 1.0), smoothstep(0.5, 0.95, h));
            }

            // One shell of stars, each somewhere in its own cell of the sky. They are points: whatever the magnification they stay a pixel or two wide
            // (px = how much of the sky a pixel covers), and how bright they are follows the counts of the real sky: ten times fainter, many times more.
            half3 Stars(float3 d, float px, float scale, float density, float dim, float bright)
            {
                float3 c = floor(d * scale);
                float3 h = fhash33(c + _Seed.xyz);
                float3 sp = normalize(c + 0.5 + (h - 0.5) * 0.8);                     // where it stands on the sphere …
                float w = px * 1.30;
                float3 in_ = abs(sp * scale - c - 0.5);
                float edge = bright > 3.0 ? 0.20 : min(0.3, w * scale * 1.6);
                float present = step(1.0 - density, fhash3(c + 3.7 + _Seed.xyz)) * step(max(in_.x, max(in_.y, in_.z)), 0.5 - edge);      // … if that is still in its cell
                float2 u = float2(fhash3(c + 9.1), fhash3(c + 5.3));
                float flux = min(bright, dim * pow(max(1.0 - u.x, 1e-4), -0.62));
                float3 o = (d - sp) / w; float q = dot(o, o);
                float I = flux * exp(-q * 1.9);
                float in2 = saturate(1.0 - length(o) * w * scale / edge);
                I += max(flux - 0.9, 0.0) * in2 * in2 * (0.10 * exp(-q * 0.16) + 0.012 * exp(-q * 0.018));      // the brightest spread a little in the lens
                return StarTint(u.y) * (I * present);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float px = max(max(length(ddx(d)), length(ddy(d))), 1e-5);
                // in the telescope the baked picture would fall apart into its texels: there it is looked up softly, and the stars and the grain carry the detail
                float mag = max(0.0, log2(0.00195 / px) - 0.8);
                half4 nb = SAMPLE_TEXTURECUBE_LOD(_NebCube, sampler_NebCube, d, min(mag * 1.25, 4.5));
                if (_Debug > 0.5) return half4(abs(nb.rgb - (d * 0.5 + 0.5)) * 8.0, 1);
                // grain finer than the baked cube holds
                float3 q = d * _NebScale + _Seed.xyz;
                float fine = fnoise3(q * 13.0) * 0.55 + fnoise3(q * 29.0 + 4.0) * 0.45;
                half3 col = nb.rgb * (0.80 + 0.40 * fine) * _NebFade;
                float T = lerp(1.0, nb.a, _NebFade);                              // what the nebula lets through
                float lat = dot(d, normalize(_BandAxis.xyz));
                float band = exp(-lat * lat * 16.0);
                // stars: a few bright ones, then ever more ever fainter ones; thickest along the galaxy
                half3 st = Stars(d, px, 17.0, 0.62, 0.30, 7.0);
                st += Stars(d, px, 53.0, 0.30 + band * 0.20, 0.085, 2.0);
                st += Stars(d, px, 131.0, 0.26 + band * 0.42, 0.040, 0.7);
                st += Stars(d, px, 290.0, 0.30 + band * 0.55, 0.018, 0.35) * saturate(1.6 - px * 640.0);
                if (px < 0.0006) st += Stars(d, px, 720.0, 0.32 + band * 0.45, 0.014, 0.4) * saturate(1.7 - px * 2600.0);       // (only the telescope shows these)
                // loose clusters
                float cl = smoothstep(0.66, 0.9, fnoise3(d * 5.0 + _Seed.zyx));
                if (cl > 0.01) st += Stars(d, px, 190.0, 0.55, 0.05, 1.2) * cl;
                col += st * _StarAmt * (0.05 + 0.95 * T * T);

                float3 S = _StarSunDir.xyz;
                float3 off = d - S;
                float ang = length(off), sd = dot(d, S);
                // dust between the planets, lit by the sun: a faint band along their plane, brightest toward the sun
                if (_Zodi.w > 0.0)
                {
                    float la = abs(dot(d, _Zodi.xyz));
                    col += _StarSunCol.rgb * half3(1.0, 0.86, 0.70) * (_Zodi.w * exp(-la * 7.0) * (0.10 + 1.6 * exp(-ang * 2.4)) * (0.75 + 0.5 * fine));
                }
                // the sun: a small disc too bright to look at, a glare that falls off fast, and the six points an iris draws from it
                float r = 0.0070 * _SunSize;
                float disk = 1.0 - smoothstep(r * 0.90, r * 1.10 + px, ang);
                half3 glare = half3(1.0, 1.0, 1.0) * (exp(-ang * 110.0 / _SunSize) * 3.6) + half3(1.0, 0.80, 0.56) * (exp(-ang * 30.0 / _SunSize) * 0.46) + half3(1.0, 0.70, 0.46) * (exp(-ang * 7.5) * 0.050 + exp(-ang * 2.2) * 0.010);
                if (sd > 0.86)
                {
                    float2 q2 = float2(dot(off, UNITY_MATRIX_V[0].xyz), dot(off, UNITY_MATRIX_V[1].xyz));
                    float w2 = max(0.0011 * _SunSize, px * 0.9), ray = 0.0;
                    [unroll] for (int k = 0; k < 3; k++)
                    {
                        float2 ax; sincos(0.36 + k * 1.0471976, ax.y, ax.x);
                        ray += exp(-abs(q2.x * ax.y - q2.y * ax.x) / w2) * exp(-abs(dot(q2, ax)) * 26.0 / _SunSize);
                    }
                    glare += half3(1.0, 0.90, 0.76) * (ray * 1.5);
                }
                col += _StarSunCol.rgb * (disk * 16.0 + glare);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            // one cube face of the nebula; drawn by hand with GL (vertices in 0..1), outside the render pipeline
            Name "NebulaBake"
            Tags { "LightMode" = "StarBake" }          // (a tag the render pipeline does not know: without one it would draw this pass every frame as well)
            ZWrite Off ZTest Always Cull Off Blend Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 st : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = float4(v.positionOS.xy * 2.0 - 1.0, 0.5, 1.0);
                // clip-space top is the first texel row (Metal, Direct3D): s runs right, t runs down
                o.st = float2(v.positionOS.x, 1.0 - v.positionOS.y) * 2.0 - 1.0;
                return o;
            }

            float Presence(float3 q) { return smoothstep(0.47, 0.72, fnoise3(q * 0.42 + 3.1) * 0.7 + fnoise3(q * 0.95 + 7.7) * 0.3); }
            float DustPresence(float3 q) { return smoothstep(0.40, 0.64, fnoise3(q * 0.5 + 19.3) * 0.7 + fnoise3(q * 1.1 + 2.9) * 0.3); }
            float3 Warp(float3 q) { return float3(fnoise3(q * 0.8 + 1.3), fnoise3(q * 0.8 + 5.2), fnoise3(q * 0.8 + 9.7)) - 0.5; }

            // billowing cloud plus fine ridged filaments
            float GasHi(float3 q)
            {
                float v = 0.0, a = 0.5;
                float3 p = q;
                for (int k = 0; k < 5; k++) { v += a * fnoise3(p); p = p * 2.03 + 17.7; a *= 0.5; }
                float rd = 0.0;
                a = 0.5; p = q * 1.7 + 31.0;
                for (int j = 0; j < 3; j++) { rd += a * (1.0 - abs(fnoise3(p) * 2.0 - 1.0)); p = p * 2.1 + 5.3; a *= 0.5; }
                float billow = smoothstep(0.40, 0.78, v);
                float fil = smoothstep(0.56, 0.80, rd) * smoothstep(0.30, 0.55, v);
                return saturate(billow + fil * 0.6);
            }
            float GasLo(float3 q)
            {
                float v = fnoise3(q) * 0.5 + fnoise3(q * 2.03 + 17.7) * 0.25 + fnoise3(q * 4.12 + 53.6) * 0.125;
                return smoothstep(0.42, 0.72, v * 1.1);
            }
            float Dust(float3 q)
            {
                float3 p = q * 1.45 + 41.0;
                float v = fnoise3(p) * 0.5 + fnoise3(p * 2.03 + 17.7) * 0.25 + fnoise3(p * 4.12 + 53.6) * 0.125 + fnoise3(p * 8.3 + 7.1) * 0.0625;
                return smoothstep(0.54, 0.72, v * 1.07);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 st = i.st;
                int f = (int)(_Face + 0.5);
                float3 dir = f == 0 ? float3(1.0, -st.y, -st.x) : f == 1 ? float3(-1.0, -st.y, st.x) : f == 2 ? float3(st.x, 1.0, st.y)
                           : f == 3 ? float3(st.x, -1.0, -st.y) : f == 4 ? float3(st.x, -st.y, 1.0) : float3(-st.x, -st.y, -1.0);
                float3 d = normalize(dir);
                if (_Debug > 0.5) return half4(d * 0.5 + 0.5, 1);

                int N = clamp((int)(_NebSteps + 0.5), 4, 32);
                float dt = 1.3 / N;
                float3 Ls = _StarSunDir.xyz;
                float jit = fhash3(d * 517.3);
                float thick = saturate(_NebAmount);
                float zone = lerp(1.0, smoothstep(-0.10, 0.80, dot(d, normalize(_NebDir.xyz)) + 0.30 * (fnoise3(d * 2.3 + _Seed.yzx) - 0.5)), _NebDir.w);
                float T = 1.0;
                float3 col = 0;
                for (int k = 0; k < N; k++)
                {
                    float depth = (k + 0.5) / N;
                    float t = 1.0 + (k + 0.5 + (jit - 0.5) * 0.7) * dt;
                    float3 q = d * (t * _NebScale) + _Seed.xyz;
                    float pres = Presence(q) * zone, dpres = DustPresence(q) * lerp(1.0, zone, 0.7);
                    if (pres + dpres < 0.004) continue;
                    float3 wq = q + Warp(q) * 0.9;
                    float dens = pres > 0.003 ? GasHi(wq) * pres : 0.0;
                    float du = dpres > 0.003 ? Dust(wq) * dpres : 0.0;
                    float aG = dens * 2.9 * thick, aD = du * 9.0 * thick;
                    float ext = aG + aD;
                    if (ext < 0.003) continue;
                    // how much sunward gas and dust stands between this point and the light
                    float3 q2 = wq + Ls * 0.14, q3 = wq + Ls * 0.40;
                    float od = (GasLo(q2) * pres * 4.2 + Dust(q2) * dpres * 9.0) * 0.16 + GasLo(q3) * pres * 4.2 * 0.30;
                    float light = exp(-od * 1.5 * thick);
                    float varN = fnoise3(wq * 1.3 + 11.0);
                    half3 gas = lerp(_NebA.rgb, _NebB.rgb, smoothstep(0.42, 0.80, varN * 0.75 + (1.0 - depth) * 0.25)) * 2.2;
                    float coreN = fnoise3(wq * 0.85 + 23.0);
                    gas += _NebC.rgb * dens * dens * dens * smoothstep(0.60, 0.86, coreN) * 1.3;   // a few hot cores
                    half3 rad = gas * (0.22 + 1.05 * light);
                    rad += gas * _StarSunCol.rgb * light * light * 0.10;                           // sunward faces pick up the star's colour
                    rad += _StarSunCol.rgb * pow(saturate(dot(d, Ls)), 6.0) * 0.03 * light;        // sunlight scattered forward
                    half3 dustRad = (_NebA.rgb + _NebB.rgb) * 0.035 * light + half3(0.010, 0.007, 0.005);
                    half3 mixRad = (rad * aG + dustRad * aD) / ext;
                    float a = 1.0 - exp(-ext * dt);
                    col += T * a * mixRad;
                    T *= 1.0 - a;
                    if (T < 0.02) break;
                }
                col *= _NebAmount;
                // the galactic band lies behind everything
                if (_MilkyK > 0.001) col += T * MilkyWay(d) * lerp(half3(1, 1, 1), _BandCol.rgb * 1.5, 0.35) * _MilkyK;
                else
                {
                    float lat = dot(d, normalize(_BandAxis.xyz));
                    float band = exp(-lat * lat * 16.0);
                    float bn = ffbm3(d * _NebScale * 2.3 + _Seed.xyz + 9.4);
                    float lane = smoothstep(0.45, 0.75, ffbm3(d * _NebScale * 3.1 + _Seed.xyz + 31.0));
                    col += T * _BandCol.rgb * band * (0.05 + 0.12 * bn) * (1.0 - lane * 0.7);
                }
                return half4(col, T);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

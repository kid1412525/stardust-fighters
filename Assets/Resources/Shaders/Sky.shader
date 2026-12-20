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
        _NebFade ("Nebula fade-in", Float) = 0
        _NebSteps ("Bake steps", Float) = 20
        _Face ("Bake face", Float) = 0
        _Debug ("Debug cube check", Float) = 0
        [NoScaleOffset] _NebCube ("Baked nebula", Cube) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Background" "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" }
        HLSLINCLUDE
        #include "StarCommon.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _NebA, _NebB, _NebC, _BandCol;
            float4 _BandAxis, _Seed;
            float _NebScale, _NebAmount, _StarAmt, _SunSize, _NebFade, _NebSteps, _Face, _Debug;
        CBUFFER_END
        TEXTURECUBE(_NebCube); SAMPLER(sampler_NebCube);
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

            half3 Stars(float3 d, float scale, float density, float size, float halo)
            {
                float3 p = d * scale;
                float3 c = floor(p), f = p - c;
                float3 h = fhash33(c + _Seed.xyz);
                float3 sp = 0.5 + (h - 0.5) * 0.7;
                float dist = length(f - sp);
                float present = step(1.0 - density, fhash3(c + 3.7 + _Seed.xyz));
                float b = fhash3(c + 9.1);
                b = b * b * b;
                float s = size * (0.55 + b);
                float I = saturate(1.0 - dist / s);
                I = I * I * (0.25 + 2.6 * b);
                I += halo * b * exp(-dist * dist / (s * s) * 0.55) * 0.22;        // the bright ones carry a soft glow
                return StarTint(h.x) * I * present;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                half4 nb = SAMPLE_TEXTURECUBE_LOD(_NebCube, sampler_NebCube, d, 0);
                if (_Debug > 0.5) return half4(abs(nb.rgb - (d * 0.5 + 0.5)) * 8.0, 1);
                // grain finer than the baked cube holds
                float3 q = d * _NebScale + _Seed.xyz;
                float fine = fnoise3(q * 13.0) * 0.55 + fnoise3(q * 29.0 + 4.0) * 0.45;
                half3 col = nb.rgb * (0.80 + 0.40 * fine) * _NebFade;
                float T = lerp(1.0, nb.a, _NebFade);                              // what the nebula lets through
                float lat = dot(d, normalize(_BandAxis.xyz));
                float band = exp(-lat * lat * 16.0);
                // stars: three fine layers, plus a sparse layer of bright ones
                half3 st = Stars(d, 70.0, 0.20 + band * 0.25, 0.12, 0.0) * 1.6 + Stars(d, 150.0, 0.30 + band * 0.4, 0.10, 0.0) + Stars(d, 290.0, 0.42 + band * 0.5, 0.09, 0.0) * 0.55;
                st += Stars(d, 24.0, 0.085 + band * 0.05, 0.085, 1.0) * 2.6;
                // loose clusters
                float cl = smoothstep(0.62, 0.9, fnoise3(d * 5.0 + _Seed.zyx));
                st += Stars(d, 210.0, 0.75, 0.10, 0.0) * cl * 0.9;
                col += st * _StarAmt * (0.06 + 0.94 * T * T);
                // sun
                float sd = dot(d, _StarSunDir.xyz);
                float ang = acos(clamp(sd, -1.0, 1.0));
                float r = 0.011 * _SunSize;
                float disk = 1.0 - smoothstep(r, r * 1.12, ang);
                float glow = exp(-ang * 38.0 / _SunSize) * 2.2 + exp(-ang * 9.0 / _SunSize) * 0.32 + exp(-ang * 2.6) * 0.07;
                col += _StarSunCol.rgb * (disk * 30.0 + glow);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            // one cube face of the nebula; drawn by hand with GL (vertices in 0..1), outside the render pipeline
            Name "NebulaBake"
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
                float T = 1.0;
                float3 col = 0;
                for (int k = 0; k < N; k++)
                {
                    float depth = (k + 0.5) / N;
                    float t = 1.0 + (k + 0.5 + (jit - 0.5) * 0.7) * dt;
                    float3 q = d * (t * _NebScale) + _Seed.xyz;
                    float pres = Presence(q), dpres = DustPresence(q);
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
                float lat = dot(d, normalize(_BandAxis.xyz));
                float band = exp(-lat * lat * 16.0);
                float bn = ffbm3(d * _NebScale * 2.3 + _Seed.xyz + 9.4);
                float lane = smoothstep(0.45, 0.75, ffbm3(d * _NebScale * 3.1 + _Seed.xyz + 31.0));
                col += T * _BandCol.rgb * band * (0.05 + 0.12 * bn) * (1.0 - lane * 0.7);
                return half4(col, T);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

// Deep space: stars, nebula, a galactic band and the sun. Drawn on a cube that follows the camera, pushed to the far plane.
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
    }
    SubShader
    {
        Tags { "RenderType" = "Background" "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" }
        Pass
        {
            Name "Sky"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "StarCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _NebA, _NebB, _NebC, _BandCol;
                float4 _BandAxis, _Seed;
                float _NebScale, _NebAmount, _StarAmt, _SunSize;
            CBUFFER_END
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

            half3 Stars(float3 d, float scale, float density, float size)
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
                I = I * I * present * (0.25 + 2.6 * b);
                half3 tint = lerp(half3(0.75, 0.85, 1.0), half3(1.0, 0.86, 0.68), h.x);
                return tint * I;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                // nebula
                float3 q = d * _NebScale + _Seed.xyz;
                float w1 = ffbm3(q);
                float n1 = ffbm3(q + w1 * 1.6 + 2.7);
                float n2 = ffbm3(q * 2.3 - w1 * 1.2 + 9.4);
                float dens = smoothstep(0.42, 0.78, n1);
                float wisps = smoothstep(0.45, 0.85, n2);
                half3 neb = _NebA.rgb * dens * (0.35 + 0.9 * wisps) + _NebB.rgb * smoothstep(0.5, 0.9, n2) * dens * 0.9 + _NebC.rgb * pow(saturate(n1 * 1.25 - 0.3), 3.0) * wisps * 1.2;
                float dark = smoothstep(0.55, 0.8, ffbm3(q * 1.7 + 31.0));          // dust lanes
                neb *= 1.0 - dark * 0.75;
                neb *= _NebAmount;
                // galactic band
                float lat = dot(d, normalize(_BandAxis.xyz));
                float band = exp(-lat * lat * 16.0);
                half3 col = neb + _BandCol.rgb * band * (0.05 + 0.10 * n2) * (1.0 - dark * 0.6);
                // stars
                float dim = 1.0 - saturate(dens * 0.6 + dark * 0.4);
                half3 st = Stars(d, 70.0, 0.20 + band * 0.25, 0.12) * 1.6 + Stars(d, 150.0, 0.30 + band * 0.4, 0.10) + Stars(d, 290.0, 0.42 + band * 0.5, 0.09) * 0.55;
                col += st * _StarAmt * (0.35 + 0.65 * dim);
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
    }
    FallBack Off
}

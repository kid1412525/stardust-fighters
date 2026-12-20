// CPU particles (Fx.cs): one quad per particle, expanded here. Premultiplied blending, so glow and smoke share one draw.
// vertex: position = centre, normal = stretch axis × length (zero → camera facing)
// uv0 = (corner x, corner y, shape, intensity), uv1 = (size, rotation, age01, seed), colour = tint (rgb sRGB, a = opacity)
// shapes: 0 soft glow · 1 flare (hot core + halo) · 2 smoke (lit puff) · 3 shock ring · 4 spark/streak · 5 fireball (burns down into lit smoke)
//         6 hex shield flash
// Smoke and fire are shaded as lumpy spheres lit by the sun, and fade out softly where they meet solid surfaces.
Shader "Star/Particle"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" }
        Pass
        {
            Name "Particle"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "StarCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float4 uv0 : TEXCOORD0; float4 uv1 : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float4 uv0 : TEXCOORD0; float4 uv1 : TEXCOORD1; float3 positionWS : TEXCOORD2; float eye : TEXCOORD3; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 c = v.positionOS.xyz;                      // world space already (mesh sits at the origin)
                float2 corner = v.uv0.xy;
                float size = v.uv1.x;
                float3 right = UNITY_MATRIX_I_V._m00_m10_m20;
                float3 up = UNITY_MATRIX_I_V._m01_m11_m21;
                float al = length(v.normalOS);
                float3 p;
                if (al > 1e-4)
                {
                    float3 an = v.normalOS / al;
                    float3 toCam = normalize(_WorldSpaceCameraPos - c);
                    float3 side = cross(an, toCam);
                    float sl = length(side);
                    side = sl > 1e-4 ? side / sl : right;
                    float dist = length(_WorldSpaceCameraPos - c);
                    float w = max(size, dist * 0.0011);
                    p = c + an * (corner.y * al * 0.5) + side * (corner.x * w);
                }
                else
                {
                    float sn, cs;
                    sincos(v.uv1.y, sn, cs);
                    float2 r = float2(corner.x * cs - corner.y * sn, corner.x * sn + corner.y * cs);
                    p = c + (right * r.x + up * r.y) * size;
                }
                o.positionWS = p;
                o.positionCS = TransformWorldToHClip(p);
                o.eye = -TransformWorldToView(p).z;
                o.color = v.color;
                // nothing may white out the view: lights dim as they come to fill the screen, and puffs thin out as the camera flies into them
                float dcam = length(_WorldSpaceCameraPos - c);
                int vs = (int)(v.uv0.z + 0.5);
                if (vs <= 1 || vs == 3 || vs == 6)
                {
                    float near = saturate(dcam / max(size * (vs == 6 ? 2.0 : vs == 3 ? 3.0 : 4.5), 1e-3));
                    o.color.a *= near * near;
                }
                else if (vs == 2 || vs == 5)
                    o.color.a *= saturate((dcam - size * 0.5) / max(size * 1.2, 1e-3));
                o.uv0 = v.uv0;
                o.uv1 = v.uv1;
                return o;
            }
            // 0 where the puff meets solid geometry, 1 in the clear (bulge: how far the puff swells toward the camera here)
            float SoftFade(Varyings i, float bulge, float range)
            {
                float2 suv = GetNormalizedScreenSpaceUV(i.positionCS);
                float sceneEye = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                return saturate((sceneEye - (i.eye - bulge)) / max(range, 0.01));
            }

            // Sun + sky on a lumpy sphere. qs: billboard coords in screen axes (already bent by the lump gradient), z: sphere height.
            half3 PuffLight(float2 qs, float z, half3 base, float thin, float3 pWS)
            {
                float3 right = UNITY_MATRIX_I_V._m00_m10_m20, up = UNITY_MATRIX_I_V._m01_m11_m21, back = UNITY_MATRIX_I_V._m02_m12_m22;
                float3 n = normalize(right * qs.x + up * qs.y + back * max(z, 0.08));
                float3 L = _StarSunDir.xyz;
                half lit = saturate(dot(n, L) * 0.6 + 0.4);
                lit *= lit;
                half3 V = normalize(_WorldSpaceCameraPos - pWS);
                half silver = pow(saturate(dot(-V, L)), 5.0) * thin;            // thin edges glow when the sun is behind the cloud
                half3 amb = lerp(_StarAmbGround.rgb, _StarAmbSky.rgb, n.y * 0.5 + 0.5) * 2.0 + _StarFillCol.rgb * saturate(dot(n, _StarFillDir.xyz) * 0.5 + 0.5);
                return base * (amb + _StarSunCol.rgb * (lit * 0.62 + silver * 0.9) + 0.02);
            }

            float2 Lumps(float2 q, float seed)
            {
                float e = 0.11;
                float2 b = q * 2.5 + seed * 9.0;
                float l0 = fnoise(b), lx = fnoise(b + float2(e * 2.5, 0)), ly = fnoise(b + float2(0, e * 2.5));
                return float2(l0 - lx, l0 - ly) * 2.6;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 q = i.uv0.xy;
                float r = length(q);
                int shape = (int)(i.uv0.z + 0.5);
                float inten = i.uv0.w;
                float age = i.uv1.z;
                float seed = i.uv1.w;
                half3 tint = pow(abs(i.color.rgb), 2.2);
                half op = i.color.a;
                if (shape == 0)
                {
                    float g = saturate(1.0 - r);
                    g = g * g;
                    return half4(tint * g * inten * op, 0);
                }
                if (shape == 1)
                {
                    float g = saturate(1.0 - r);
                    float halo = g * g * g;
                    float core = exp(-r * r * 28.0);
                    float rays = exp(-abs(q.y) * 34.0) * exp(-abs(q.x) * 2.6) * 0.6 + exp(-abs(q.x) * 34.0) * exp(-abs(q.y) * 4.5) * 0.25;
                    half3 c = tint * (halo * 0.8 + rays) + half3(1, 1, 1) * core * 1.6;
                    return half4(c * inten * op, 0);
                }
                float sn_, cs_;
                sincos(i.uv1.y, sn_, cs_);
                float psize = i.uv1.x;
                if (shape == 2)
                {
                    float n = ffbm(q * 1.6 + seed * 17.0 + float2(0, age * 0.5));
                    float n2 = fnoise(q * 5.5 + seed * 31.0 - age * 0.8);
                    float body = saturate(1.0 - r);
                    float dens = body * (0.5 + n * 0.95 + n2 * 0.16);
                    float er = 0.15 + age * 0.36;
                    float a = smoothstep(er, er + 0.40, dens);
                    float z = sqrt(saturate(1.0 - r * r));
                    float2 ql = q + Lumps(q, seed);
                    float2 qs = float2(ql.x * cs_ - ql.y * sn_, ql.x * sn_ + ql.y * cs_);
                    a *= op * (1.0 - age) * (1.0 - age * 0.3) * SoftFade(i, z * psize * 0.5, psize * 0.5);
                    half3 c = PuffLight(qs, z, tint * (0.75 + 0.5 * n), 1.0 - a, i.positionWS);
                    c += half3(1.0, 0.45, 0.12) * inten * pow(saturate(1.0 - age * 2.2), 2.0) * n;     // still glowing when young
                    return half4(c * a, a);
                }
                if (shape == 3)
                {
                    float w = 0.06 + age * 0.05;
                    float ring = exp(-pow((r - 0.86) / w, 2.0));
                    float inner = saturate(1.0 - r / 0.86) * 0.12;
                    return half4(tint * (ring + inner) * inten * op * (1.0 - age), 0);
                }
                if (shape == 4)
                {
                    float x = abs(q.x);
                    float y = q.y * 0.5 + 0.5;
                    float body = exp(-x * x * 9.0) * smoothstep(0.0, 0.15, y) * smoothstep(0.0, 0.5, 1.0 - y);
                    half3 c = tint * body + half3(1, 1, 1) * exp(-x * x * 60.0) * smoothstep(0.3, 1.0, y) * 0.8;
                    return half4(c * inten * op, 0);
                }
                if (shape == 5)
                {
                    float2 w = q * (1.0 + age * 0.22);
                    float n = ffbm(w * 2.0 + seed * 23.0 + float2(age * 0.9, -age * 0.5));
                    float n2 = fnoise(w * 6.2 + seed * 41.0 + age * 1.7);
                    float body = saturate(1.0 - r);
                    float d = body * (0.5 + n * 1.0 + n2 * 0.2);
                    float edge = 0.18 + age * 0.52;
                    float a = smoothstep(edge, edge + 0.20, d);
                    float T = saturate(d * 1.55 - age * 1.35 + 0.30);                 // temperature: hot core, cooling with age
                    half3 fire = lerp(half3(0.55, 0.06, 0.01), half3(1.9, 0.62, 0.09), smoothstep(0.10, 0.42, T));
                    fire = lerp(fire, half3(3.3, 1.9, 0.55), smoothstep(0.42, 0.74, T));
                    fire = lerp(fire, half3(4.6, 3.8, 2.4), smoothstep(0.76, 0.99, T));
                    float glowAmt = saturate(1.2 - age * 1.55);
                    half3 emit = fire * tint * inten * glowAmt * smoothstep(0.02, 0.2, T) * 0.62;
                    float z = sqrt(saturate(1.0 - r * r));
                    float soft = SoftFade(i, z * psize * 0.5, psize * 0.45);
                    // burns down into lit, lumpy smoke that still glows from inside for a while
                    float sa = a * saturate((age - 0.16) * 1.7) * (1.0 - smoothstep(0.72, 1.0, age)) * 0.9;
                    float2 ql = q + Lumps(q, seed);
                    float2 qs = float2(ql.x * cs_ - ql.y * sn_, ql.x * sn_ + ql.y * cs_);
                    half3 smoke = PuffLight(qs, z, half3(0.16, 0.145, 0.14) * (0.55 + n), 1.0 - a, i.positionWS);
                    smoke += half3(1.0, 0.36, 0.08) * T * glowAmt * 0.35;
                    return half4((emit * a + smoke * sa) * op * soft, sa * op * soft);
                }
                {
                    // hex shield flash
                    float2 h = q * 5.0;
                    float2 a2 = float2(h.x * 1.1547, h.y + h.x * 0.57735);
                    float2 f = frac(a2) - 0.5;
                    float cell = max(abs(f.x), abs(f.y));
                    float lines = smoothstep(0.38, 0.5, cell);
                    float g = saturate(1.0 - r);
                    float wave = exp(-pow((r - age * 1.1) / 0.16, 2.0));
                    half3 c = tint * (g * g * 0.5 + lines * g * 1.2 + wave * 0.9) + half3(1, 1, 1) * exp(-r * r * 30.0) * (1.0 - age);
                    return half4(c * inten * op * (1.0 - age), 0);
                }
            }
            ENDHLSL
        }
    }
    FallBack Off
}

// CPU particles (Fx.cs): one quad per particle, expanded here. Premultiplied blending, so glow and smoke share one draw.
// vertex: position = centre, normal = stretch axis × length (zero → camera facing; for shock fronts: what the ring lies across)
// uv0 = (corner x, corner y, shape, intensity), uv1 = (size, rotation, age01, seed), colour = tint (rgb sRGB, a = opacity)
// shapes: 0 soft glow · 1 flare (hot core + halo) · 2 smoke (lit puff) · 3 shock ring · 4 spark/streak · 5 fireball (burns down into lit smoke)
//         6 hex shield flash · 7 ribbon of fire and smoke behind something burning (centre = a point of its spine, normal = its direction, rotation = length along it, age per end)
//         8–10 fireball, 11 burst out of a surface, 12–13 fire that burns on, 16–18 smoke only: flipbooks of computed gas (Tools/vfx/blast.py), lit from any side
//         (axis = where "up" points for 11–13; for these uv1.y = length of the plume; for the others the roll)
// Smoke and fire are shaded as lumpy spheres lit by the sun, and fade out softly where they meet solid surfaces.
Shader "Star/Particle"
{
    Properties
    {
        [NoScaleOffset] _VfxA ("Flipbooks: lit from right, left, top; cover", 2DArray) = "" {}
        [NoScaleOffset] _VfxB ("Flipbooks: lit from below, front, back; own glow", 2DArray) = "" {}
    }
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
            TEXTURE2D_ARRAY(_VfxA); SAMPLER(sampler_VfxA);
            TEXTURE2D_ARRAY(_VfxB); SAMPLER(sampler_VfxB);
            float _StarNoDepth;                                       // (the mirror's little camera makes no depth picture)
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float4 uv0 : TEXCOORD0; float4 uv1 : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float4 uv0 : TEXCOORD0; float4 uv1 : TEXCOORD1; float3 positionWS : TEXCOORD2; float eye : TEXCOORD3; float3 side : TEXCOORD4; };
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
                o.side = 0;
                if (v.uv0.z > 7.5)
                {
                    // a flipbook: how the sun stands to the picture's own axes goes along in "side"
                    int fb = (int)(v.uv0.z + 0.5) - 8;
                    float3 back = _WorldSpaceCameraPos - c; float far = max(length(back), 1e-3); back /= far;
                    float3 ax, ay;
                    if ((fb >= 3 && fb < 8) && al > 1e-4)
                    {
                        float3 an = v.normalOS / al;
                        float3 pr = an - back * dot(an, back);                 // the axis as the eye sees it
                        float pl = length(pr);
                        ay = pl > 0.05 ? pr / pl : up;
                        ax = normalize(cross(ay, back));
                        float len = fb == 3 ? size * 2.0 : v.uv1.y, foot = fb == 3 ? 0.72 : 0.86;
                        float t = (corner.y + foot) * 0.5 * len;
                        p = c + an * t + ay * (t * saturate(0.6 - pl)) + ax * (corner.x * size);
                    }
                    else
                    {
                        float sn, cs;
                        sincos(v.uv1.y, sn, cs);
                        ax = right * cs + up * sn; ay = up * cs - right * sn;
                        p = c + (ax * corner.x + ay * corner.y) * size;
                    }
                    o.side = float3(dot(_StarSunDir.xyz, ax), dot(_StarSunDir.xyz, ay), dot(_StarSunDir.xyz, back));
                }
                else if (v.uv0.z > 6.5)
                {
                    float3 toCam = _WorldSpaceCameraPos - c;
                    float3 sd = cross(v.normalOS, toCam);
                    float sl = length(sd);
                    sd = sl > 1e-4 ? sd / sl : right;
                    o.side = sd;
                    p = c + sd * (corner.x * max(size, length(toCam) * 0.0009));
                }
                else if (al > 1e-4 && v.uv0.z > 2.5 && v.uv0.z < 3.5)
                {
                    // a front spreading in a plane of its own: seen at an angle it is an ellipse, not a sticker facing the camera
                    float3 an = v.normalOS / al;
                    float3 t = normalize(cross(an, abs(an.y) < 0.9 ? float3(0, 1, 0) : float3(1, 0, 0)));
                    p = c + (t * corner.x + cross(an, t) * corner.y) * size;
                }
                else if (al > 1e-4)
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
                // a cloud is a ball, not a card: it stands in the depth picture with its front, and where something solid runs into it the soft fade does the rest
                // (else every puff that touches a deck is cut off along a straight line)
                if (v.uv0.z > 7.5 || (v.uv0.z > 1.5 && v.uv0.z < 2.5) || (v.uv0.z > 4.5 && v.uv0.z < 5.5))
                {
                    float3 tc = _WorldSpaceCameraPos - p; float td = max(length(tc), 1e-3);
                    float4 fc = TransformWorldToHClip(p + tc / td * min(size * 0.45, td * 0.5));
                    if (_StarNoDepth < 0.5 && fc.w > 1e-3) o.positionCS.z = fc.z / fc.w * o.positionCS.w;
                }
                o.color = v.color;
                // nothing may white out the view: lights dim as they come to fill the screen, and puffs thin out as the camera flies into them
                float dcam = length(_WorldSpaceCameraPos - c);
                int vs = (int)(v.uv0.z + 0.5);
                if (vs <= 1 || vs == 3 || vs == 6)
                {
                    float near = saturate(dcam / max(size * (vs == 6 ? 2.0 : vs == 3 ? 1.6 : 6.0), 1e-3));
                    o.color.a *= near * near;
                }
                else if (vs >= 8)
                    o.color.a *= smoothstep(0.55, 2.1, dcam / max(size, 1e-3));
                else if (vs == 2 || vs == 5)
                    o.color.a *= saturate((dcam - size * 0.5) / max(size * 1.2, 1e-3));
                else if (vs == 7)
                    o.color.a *= saturate((dcam - size) / max(size * 2.5, 1e-3));
                o.uv0 = v.uv0;
                o.uv1 = v.uv1;
                return o;
            }
            // 0 where the puff meets solid geometry, 1 in the clear (bulge: how far the puff swells toward the camera here)
            float SoftFade(Varyings i, float bulge, float range)
            {
                if (_StarNoDepth > 0.5) return 1.0;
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
                half3 lightIn = amb + _StarSunCol.rgb * (lit * 0.62 + silver * 0.9) + 0.02;
                if (_StarBayA.x > 0.5)
                {
                    // steam in the launch hall: lit by its lamps from above, by the burner from behind
                    StarBayAt(pWS);
                    float d = StarBayP.z - _StarBayA.w;
                    half3 in_ = (0.34 + 0.42 * saturate(n.y * 0.5 + 0.5)) * BayCool * _StarBayA.y + half3(0.34, 0.76, 1.0) * (_StarBayA.z * 1.1 / (1.0 + d * d * 0.02));
                    lightIn = lerp(lightIn, in_, StarBayW);
                }
                return base * lightIn;
            }

            // 1 in the middle, 0 at the rim: a slow warp pulls the outline about, so that no puff is a disc
            float Torn(float2 q, float r, float seed)
            {
                float2 warp = float2(fnoise(q * 1.25 + seed * 11.0), fnoise(q * 1.25 + seed * 29.0 + 4.7)) - 0.5;
                return saturate(1.0 - length(q * 1.06 + warp * 0.75)) * smoothstep(1.0, 0.72, r);
            }
            // the finer curds of a cloud that has grown large on the screen (px: size of a pixel in sprite units)
            float Curds(float2 q, float px, float seed)
            {
                float a = saturate(1.3 - px * 26.0), b = saturate(1.3 - px * 62.0);
                float c = 0.0;
                if (a > 0.0) c += a * 0.34 * (fnoise(q * 13.0 + seed * 7.0) - 0.5);
                if (b > 0.0) c += b * 0.20 * (fnoise(q * 31.0 + seed * 3.0) - 0.5);
                return c;
            }

            float2 Lumps(float2 q, float seed)
            {
                float e = 0.11;
                float2 b = q * 2.5 + seed * 9.0;
                float l0 = fnoise(b), lx = fnoise(b + float2(e * 2.5, 0)), ly = fnoise(b + float2(0, e * 2.5));
                return float2(l0 - lx, l0 - ly) * 2.6;
            }

            // the light of hot soot: deep red where it is nearly out, orange, yellow, and white only in the heart of a young blast
            half3 SootFire(float g)
            {
                half3 c = lerp(half3(1.0, 0.10, 0.008), half3(1.0, 0.30, 0.045), smoothstep(0.02, 0.30, g));
                c = lerp(c, half3(1.0, 0.52, 0.14), smoothstep(0.25, 0.75, g));
                c = lerp(c, half3(1.0, 0.80, 0.46), smoothstep(0.70, 1.5, g));
                float k = pow(max(g, 1e-4), 1.55) * 4.7;
                return c * (k / (1.0 + k * 0.13));                                    // (however hot, it keeps its folds: no white discs)
            }

            half4 Flipbook(Varyings i, int fb, float2 q, float2 gx, float2 gy)
            {
                bool puff = fb >= 8; int sl = puff ? fb - 8 : fb;
                float age = i.uv1.z, seed = i.uv1.w, inten = i.uv0.w, op = i.color.a;
                // which two pictures, and how far between them
                float fr = sl >= 4 ? frac(age) * 64.0 : clamp(64.0 * pow(saturate(puff ? lerp(0.30, 1.0, age) : age), 0.625) - 0.35, 0.0, 63.0);
                float f0 = floor(fr), f1 = sl >= 4 ? fmod(f0 + 1.0, 64.0) : min(f0 + 1.0, 63.0), ft = fr - f0;
                float flip = frac(seed * 17.31) > 0.5 ? -1.0 : 1.0;
                float2 uv = clamp(float2(q.x * flip, q.y) * 0.5 + 0.5, 0.005, 0.995);
                float2 u0 = (float2(fmod(f0, 8.0), 7.0 - floor(f0 / 8.0)) + uv) / 8.0, u1 = (float2(fmod(f1, 8.0), 7.0 - floor(f1 / 8.0)) + uv) / 8.0;
                gx *= float2(flip, 1.0) / 16.0; gy *= float2(flip, 1.0) / 16.0;
                half4 a = lerp(SAMPLE_TEXTURE2D_ARRAY_GRAD(_VfxA, sampler_VfxA, u0, sl, gx, gy), SAMPLE_TEXTURE2D_ARRAY_GRAD(_VfxA, sampler_VfxA, u1, sl, gx, gy), ft);
                half4 b = lerp(SAMPLE_TEXTURE2D_ARRAY_GRAD(_VfxB, sampler_VfxB, u0, sl, gx, gy), SAMPLE_TEXTURE2D_ARRAY_GRAD(_VfxB, sampler_VfxB, u1, sl, gx, gy), ft);
                a.rgb *= a.rgb; b *= b;                                              // (stored as square roots)
                float cover = a.a, glow = b.a * 2.4;
                float3 L = i.side; L.x *= flip;
                float3 w = L * L;
                float sun = (L.x > 0.0 ? a.r : a.g) * w.x + (L.y > 0.0 ? a.b : b.r) * w.y + (L.z > 0.0 ? b.g : b.b) * w.z;
                sun *= clamp(0.35 + 1.15 * sun / max(cover, 1e-3), 0.0, 1.4);
                float all = (a.r + a.g + a.b + b.r + b.g + b.b) / 6.0;
                half3 tint = pow(abs(i.color.rgb), 2.2);
                half3 light = _StarSunCol.rgb * sun + (_StarAmbSky.rgb + _StarAmbGround.rgb + _StarFillCol.rgb * 0.45) * (all * 1.6);
                half3 c = tint * light + SootFire(glow * (puff ? 0.55 * inten : inten));
                if (puff) op *= saturate(age * 9.0);
                { float2 ed = saturate((1.0 - abs(q)) * 7.0); op *= ed.x * ed.y; }                    // (nothing may reach the edge of the picture: it would be cut off square)
                c *= lerp(0.42, 1.0, smoothstep(1.2, 5.0, length(_WorldSpaceCameraPos - i.positionWS) / max(i.uv1.x, 1e-3)));      // close by the eye looks into the folds of the fire, not at a white disc
                float z = sqrt(saturate(1.0 - dot(q, q)));
                float soft = SoftFade(i, z * i.uv1.x * 0.45, i.uv1.x * (sl >= 3 && !puff ? 0.10 : 0.34));
                return half4(c, cover) * (op * soft);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 q = i.uv0.xy;
                float2 qx = ddx(q), qy = ddy(q);
                if (i.uv0.z > 7.5) return Flipbook(i, (int)(i.uv0.z + 0.5) - 8, q, qx, qy);
                float r = length(q);
                float2 dq = fwidth(q);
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
                    // (never thinner than a pixel, and faded out before the sprite ends)
                    float2 rw = max(0.0294, dq * 0.8), rk = 0.0294 / rw, re = saturate(1.0 - abs(q)); re *= re;
                    float rays = exp(-abs(q.y) / rw.y) * rk.y * exp(-abs(q.x) * 2.2) * re.x * 0.7 + exp(-abs(q.x) / rw.x) * rk.x * exp(-abs(q.y) * 4.0) * re.y * 0.28;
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
                    float body = Torn(q, r, seed);
                    float dens = body * (0.5 + n * 0.95 + n2 * 0.16 + Curds(q, dq.x, seed));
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
                    // a sheet of thin hot gas driven outward: brightest just behind its edge, soft on both sides, drawn out into rays; whole stretches of it stay dim
                    float2 dir = q / max(r, 1e-4);
                    float n1 = fnoise(dir * 1.55 + seed * 19.0), n2 = fnoise(dir * 7.0 + seed * 7.0), n3 = fnoise(dir * 27.0 + seed * 3.0), n4 = fnoise(dir * 83.0 + seed * 5.0);
                    float aa = max(dq.x, dq.y) * 1.5;
                    n4 = lerp(0.5, n4, saturate(1.5 - aa * 30.0)); n3 = lerp(0.5, n3, saturate(1.5 - aa * 10.0));          // (rays finer than a pixel are only noise)
                    float x = r / 0.88 + (n2 - 0.5) * 0.024 + (n3 - 0.5) * 0.020 + (n4 - 0.5) * 0.008;
                    float w = 0.035 + 0.075 * age;
                    float front = 1.0 - smoothstep(1.0 - aa - w * 0.35, 1.0 + w * (0.75 + 1.35 * n3) + aa, x);
                    float back = exp(min(x - 1.0, 0.0) / max(w, aa));
                    float rays = 0.30 + 0.75 * n3 + 0.65 * n4;
                    float veil = pow(saturate(x), 4.0) * 0.13 * (0.35 + 0.8 * n3) * (0.5 + n2);
                    float patchy = 0.05 + 0.95 * smoothstep(0.30 + 0.22 * age, 0.74, n1 * 0.72 + n2 * 0.28);
                    float fadeR = 1.0 - age;
                    // it has no thickness: seen along its plane it would be a hard line, and close by a curtain across the picture. There it thins out
                    float3 look = _WorldSpaceCameraPos - i.positionWS; float away = max(length(look), 1e-3);
                    float3 pn = cross(ddx(i.positionWS), ddy(i.positionWS));
                    float facing = abs(dot(pn, look)) / max(length(pn) * away, 1e-9);
                    op *= smoothstep(0.06, 0.42, facing) * smoothstep(0.12, 0.75, away / max(psize, 1e-3));
                    return half4((tint * (back * rays + veil) + half3(1, 1, 1) * (back * back * rays * 0.35 * fadeR)) * (front * patchy * fadeR * fadeR * inten * op * 0.27), 0);
                }
                if (shape == 4)
                {
                    float x = abs(q.x);
                    float y = q.y * 0.5 + 0.5;
                    float body = exp(-x * x * 9.0) * smoothstep(0.0, 0.15, y) * smoothstep(0.0, 0.5, 1.0 - y);
                    float s0 = max(0.129, dq.x * 0.75);                                    // a hair of light stays a line, not a row of dots
                    half3 c = tint * body + half3(1, 1, 1) * exp(-x * x / (s0 * s0)) * (0.129 / s0) * smoothstep(0.25, 0.85, y) * smoothstep(0.0, 0.12, 1.0 - y) * 0.8;
                    return half4(c * inten * op, 0);
                }
                if (shape == 5)
                {
                    float2 w = q * (1.0 + age * 0.22);
                    float n = ffbm(w * 2.0 + seed * 23.0 + float2(age * 0.9, -age * 0.5));
                    float n2 = fnoise(w * 6.2 + seed * 41.0 + age * 1.7);
                    float body = Torn(q, r, seed);
                    float d = body * (0.5 + n * 1.0 + n2 * 0.2 + Curds(q, dq.x, seed));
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
                    // a puff hides what burns behind it: the ball keeps its folds instead of adding up to a white disc
                    float cover = max(sa, a * 0.80 * (1.0 - smoothstep(0.55, 0.95, age)));
                    return half4((emit * a + smoke * sa) * op * soft, cover * op * soft);
                }
                if (shape == 7)
                {
                    float x = q.x, u = i.uv1.y;
                    float n = ffbm(float2(x * 0.85 + seed * 3.0, u * 0.21 + seed));
                    float n2 = fnoise(float2(x * 2.6 - seed, u * 0.75 + seed * 5.0));
                    // seen almost end-on the lumps are squeezed together like the teeth of a comb: there it is a smooth streak instead
                    float fw = fwidth(x), fu = fwidth(u);
                    n = lerp(0.5, n, saturate(2.0 - 0.55 * fu / max(fw, 1e-4))); n2 = lerp(0.5, n2, saturate(1.6 - 0.75 * fu / max(fw, 1e-4)));
                    // seen from close by it is made of wisps: finer lumps, fixed in space, come in as they grow larger than a few pixels
                    float px = length(fwidth(i.positionWS));
                    float3 wp = i.positionWS;
                    float fine = saturate(1.0 - px * 0.7) * (fnoise(wp.xz * 0.9 + wp.y * 0.8) - 0.5) + saturate(1.0 - px * 2.2) * 0.7 * (fnoise(wp.yx * 2.7 + wp.z * 2.3) - 0.5);
                    float body = 1.0 - x * x;
                    float er = 0.10 + age * 0.46;
                    float a = smoothstep(er, er + 0.34, body * (0.36 + 0.80 * n + 0.22 * n2 + 0.75 * fine));
                    a *= lerp(0.62, 1.0, saturate(i.eye / 90.0));
                    // flame near the source, cooling through orange into smoke
                    float T = saturate((1.0 - age * 5.0) * (0.62 + 0.55 * n) + 0.25 * body - 0.18) * saturate(1.0 - age * 3.4);
                    half3 fire = lerp(half3(0.50, 0.06, 0.01), half3(1.9, 0.62, 0.09), smoothstep(0.06, 0.40, T));
                    fire = lerp(fire, half3(3.4, 2.0, 0.65), smoothstep(0.40, 0.85, T));
                    half3 emit = fire * smoothstep(0.02, 0.18, T) * inten;
                    float z = sqrt(saturate(1.0 - x * x));
                    float3 V = normalize(_WorldSpaceCameraPos - i.positionWS), L = _StarSunDir.xyz;
                    float3 nn = normalize(i.side * (x + (n2 - 0.5) * 0.9) + V * max(z, 0.1));
                    half lit = saturate(dot(nn, L) * 0.6 + 0.4);
                    half silver = pow(saturate(dot(-V, L)), 5.0) * (1.0 - a);
                    half3 amb = lerp(_StarAmbGround.rgb, _StarAmbSky.rgb, nn.y * 0.5 + 0.5) * 2.0 + _StarFillCol.rgb * saturate(dot(nn, _StarFillDir.xyz) * 0.5 + 0.5);
                    half3 smoke = tint * (0.7 + 0.6 * n) * (amb + _StarSunCol.rgb * (lit * lit * 0.62 + silver * 0.9) + 0.02);
                    float fadeA = pow(saturate(1.0 - age), 1.25) * op;
                    float cov = a * fadeA * saturate(0.25 + age * 9.0);
                    return half4(emit * a * op + smoke * cov, cov);
                }
                {
                    // shield flash: honeycomb cells lighting up outward from the point of impact
                    float2 h = StarHex(q * 5.0 + seed * 13.0);
                    float lines = StarHexLine(h, 0.05, max(dq.x, dq.y) * 5.0);
                    float g = saturate(1.0 - r), ge = smoothstep(0.0, 0.35, g);          // (nothing left at the edge of the sprite)
                    float wave = exp(-pow((r - age * 0.95) / 0.16, 2.0)) * ge;
                    half3 c = tint * (g * g * (0.20 + 0.8 * h.y * h.y) + lines * g * 1.5 + wave * (0.25 + lines * 1.6)) + half3(1, 1, 1) * exp(-r * r * 30.0) * (1.0 - age);
                    return half4(c * inten * op * (1.0 - age), 0);
                }
            }
            ENDHLSL
        }
    }
    FallBack Off
}

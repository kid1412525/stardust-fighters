// Ship plating. Colour from vertex colours (sRGB); alpha = 1 - e where e ≈ 0.12 marks a "window zone" and e ≥ 0.5 is emissive.
// Adds procedural panel lines, lit windows, battle damage, and a clip plane used when a capital ship breaks in two.
Shader "Star/Hull"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _PanelScale ("Panel size (m)", Float) = 16
        _PanelAmt ("Panel strength", Float) = 1
        _WinColor ("Window colour", Color) = (1, 0.85, 0.6, 1)
        _WinSize ("Window cell (m)", Vector) = (5, 3.4, 0, 0)
        _WinGlow ("Window glow", Float) = 3
        _Emission ("Emission boost", Float) = 4
        _Gloss ("Gloss", Float) = 0.25
        _Shine ("Shine", Float) = 40
        _Rim ("Rim", Float) = 1
        _Damage ("Damage", Range(0,1)) = 0
        _Heat ("Heat", Range(0,1)) = 0
        _DmgScale ("Damage noise scale", Float) = 0.03
        _Flash ("Flash", Range(0,1)) = 0
        _FlashColor ("Flash colour", Color) = (1,1,1,1)
        _ClipZ ("Clip plane z (object)", Float) = 0
        _ClipSign ("Clip side (0 off)", Float) = 0
        _Glass ("Glass", Float) = 0
        _Wear ("Weathering", Range(0,1)) = 1
        _Bump ("Plate relief", Float) = 1
        [HideInInspector] _Hit0 ("Hit 0", Vector) = (0,0,0,0)
        [HideInInspector] _HitH0 ("Hit heat 0", Vector) = (0,0,0,0)
        [HideInInspector] _Hit1 ("Hit 1", Vector) = (0,0,0,0)
        [HideInInspector] _HitH1 ("Hit heat 1", Vector) = (0,0,0,0)
        [HideInInspector] _Hit2 ("Hit 2", Vector) = (0,0,0,0)
        [HideInInspector] _HitH2 ("Hit heat 2", Vector) = (0,0,0,0)
        [HideInInspector] _Hit3 ("Hit 3", Vector) = (0,0,0,0)
        [HideInInspector] _HitH3 ("Hit heat 3", Vector) = (0,0,0,0)
        [HideInInspector] _Hit4 ("Hit 4", Vector) = (0,0,0,0)
        [HideInInspector] _HitH4 ("Hit heat 4", Vector) = (0,0,0,0)
        [HideInInspector] _Hit5 ("Hit 5", Vector) = (0,0,0,0)
        [HideInInspector] _HitH5 ("Hit heat 5", Vector) = (0,0,0,0)
        [HideInInspector] _Hit6 ("Hit 6", Vector) = (0,0,0,0)
        [HideInInspector] _HitH6 ("Hit heat 6", Vector) = (0,0,0,0)
        [HideInInspector] _Hit7 ("Hit 7", Vector) = (0,0,0,0)
        [HideInInspector] _HitH7 ("Hit heat 7", Vector) = (0,0,0,0)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    HLSLINCLUDE
    #include "StarCommon.hlsl"

    CBUFFER_START(UnityPerMaterial)
        half4 _Color, _WinColor, _FlashColor;
        float4 _WinSize;
        float _PanelScale, _PanelAmt, _WinGlow, _Emission, _Gloss, _Shine, _Rim, _Damage, _Heat, _DmgScale, _Flash, _ClipZ, _ClipSign, _Glass, _Cull;
        float _Wear, _Bump;
        float4 _Hit0, _Hit1, _Hit2, _Hit3, _Hit4, _Hit5, _Hit6, _Hit7;          // xyz centre (object space), w radius (0 = none)
        float4 _HitH0, _HitH1, _HitH2, _HitH3, _HitH4, _HitH5, _HitH6, _HitH7;  // x heat 1→0, y seed
    CBUFFER_END

    struct Attributes
    {
        float4 positionOS : POSITION;
        float3 normalOS : NORMAL;
        half4 color : COLOR;
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };

    void StarClip(float3 pOS)
    {
        if (_ClipSign != 0.0)
        {
            float jag = (fnoise(pOS.xy * 0.09) - 0.5) * 26.0 + (fnoise(pOS.xy * 0.4) - 0.5) * 6.0;
            clip((pOS.z - _ClipZ + jag) * _ClipSign);
        }
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_instancing

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : TEXCOORD2;
                float3 positionOS : TEXCOORD3;
                half3 normalOS : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 pWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionWS = pWS;
                o.positionCS = TransformWorldToHClip(pWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color;
                o.positionOS = v.positionOS.xyz;
                o.normalOS = v.normalOS;
                return o;
            }

            half4 frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 pOS = i.positionOS;
                StarClip(pOS);
                half3 hot = half3(1.0, 0.36, 0.07);
                if (!IS_FRONT_VFACE(face, true, false))
                {
                    // torn interior: glowing decks
                    float n = fnoise3(pOS * 0.07 + float3(0, _StarTime * 0.4, 0));
                    float decks = smoothstep(0.35, 0.5, abs(frac(pOS.y * 0.09) - 0.5));
                    half3 inner = lerp(half3(0.9, 0.2, 0.03), half3(1.0, 0.75, 0.35), n) * (0.6 + 3.5 * n * decks);
                    return half4(inner * saturate(_Heat * 2.0 + 0.35), 1);
                }

                half3 albedo = pow(abs(i.color.rgb), 2.2) * _Color.rgb;
                half e = 1.0 - i.color.a;
                float3 nOS = normalize(i.normalOS);
                float3 an = abs(nOS);
                bool topFace = an.y > max(an.x, an.z);
                // planar mapping along the dominant axis, with its tangent frame (object space)
                float2 uv; float3 T, B;
                if (topFace) { uv = pOS.xz; T = float3(1, 0, 0); B = float3(0, 0, 1); }
                else if (an.x > an.z) { uv = pOS.zy; T = float3(0, 0, 1); B = float3(0, 1, 0); }
                else { uv = pOS.xy; T = float3(1, 0, 0); B = float3(0, 1, 0); }
                float2 slope = 0;          // surface relief: dh/du, dh/dv
                half glossK = 1.0;         // local gloss multiplier
                half bare = 0;             // exposed bare metal
                half3 emis = 0;

                // timber deck: planks instead of plates
                half wood = (topFace && nOS.y > 0.0) ? saturate((albedo.r - albedo.b * 1.45) * 12.0) : 0.0;
                if (wood > 0.01)
                {
                    float pw = max(0.35, _PanelScale * 0.075);
                    float px = uv.x / pw;
                    float cpx = floor(px), fpx = frac(px);
                    float aap = fwidth(px);
                    float visp = saturate(1.3 - aap * 4.0);
                    float ex = min(fpx, 1.0 - fpx);
                    float seam = 1.0 - smoothstep(0.05, 0.05 + aap * 1.5, ex);
                    float pz = uv.y / (pw * 13.0) + fhash(float2(cpx, 2.3));
                    float fz = frac(pz);
                    float butt = 1.0 - smoothstep(0.012, 0.012 + fwidth(pz) * 1.5, min(fz, 1.0 - fz));
                    float ph = fhash(float2(cpx, floor(pz)));
                    float grain = fnoise(float2(uv.x / pw * 6.0, uv.y / pw * 0.35));
                    half3 w = albedo * (0.86 + 0.26 * ph) * (0.93 + 0.14 * grain);
                    w *= 1.0 - max(seam, butt) * 0.5 * visp;
                    albedo = lerp(albedo, w, wood * visp + wood * (1.0 - visp) * 0.0);
                    slope.x += (fpx < 0.5 ? 1.0 : -1.0) * seam * 0.5 * visp * wood;
                    glossK *= 1.0 - 0.75 * wood;
                }

                // ── plating: two scales of plates with grooved seams, per-plate tone / tilt / gloss ──
                float pamt = _PanelAmt * (1.0 - wood);
                float chipMask = 0;
                if (pamt > 0.001)
                {
                    float2 p1 = uv / (_PanelScale * (topFace ? float2(1.4, 1.4) : float2(2.6, 1.0)));     // long strakes along the sides
                    p1.x += fhash(float2(floor(p1.y), 3.1)) * 0.7;                // staggered courses
                    float2 c1 = floor(p1), f1 = frac(p1);
                    float h1 = fhash(c1 + 0.37);
                    float2 p2 = p1 * 3.0;
                    p2.x += fhash(float2(floor(p2.y), 7.7)) * 0.6;
                    float2 c2 = floor(p2), f2 = frac(p2);
                    float h2 = fhash(c2 + 5.11);
                    float aa1 = max(fwidth(p1.x), fwidth(p1.y));
                    float aa2 = aa1 * 3.0;
                    float vis1 = saturate(1.2 - aa1 * 5.0), vis2 = saturate(1.2 - aa2 * 5.0);
                    float2 d1 = min(f1, 1.0 - f1), d2 = min(f2, 1.0 - f2);
                    float e1 = min(d1.x, d1.y), e2 = min(d2.x, d2.y);
                    float line1 = 1.0 - smoothstep(0.012, 0.012 + aa1 * 1.5, e1);
                    float line2 = 1.0 - smoothstep(0.02, 0.02 + aa2 * 1.5, e2);
                    float tone = 1.0 + ((h1 - 0.5) * 0.085 * vis1 + (h2 - 0.5) * 0.05 * vis2) * pamt;
                    tone *= 1.0 - (line1 * 0.24 * vis1 + line2 * 0.08 * vis2) * pamt;
                    // a few service hatches / darker inset panels
                    float hatch = step(0.93, h2) * vis2;
                    tone *= 1.0 - hatch * 0.25 * pamt;
                    albedo *= tone;
                    // groove relief: the plate edge rolls into the seam; each plate also sits at its own slight angle
                    float2 g1 = (1.0 - smoothstep(0.0, 0.028, d1)) * sign(0.5 - f1);
                    float2 g2 = (1.0 - smoothstep(0.0, 0.04, d2)) * sign(0.5 - f2);
                    slope += (g1 * 0.42 * vis1 + g2 * 0.20 * vis2) * pamt;
                    slope += (float2(fhash(c1 + 2.9), fhash(c1 + 8.3)) - 0.5) * 0.055 * vis1 * pamt;
                    slope += (float2(fhash(c2 + 1.3), fhash(c2 + 6.1)) - 0.5) * 0.03 * vis2 * pamt;
                    glossK *= 0.72 + 0.56 * lerp(0.5, h1, vis1) + (hatch * 0.5);
                    // paint chipped back to metal along the seams
                    float cn = fnoise(p2 * 9.0 + 3.7);
                    chipMask = smoothstep(0.72, 0.86, cn) * (1.0 - smoothstep(0.02, 0.08, e2)) * vis2 * pamt * 0.55;
                }

                // ── weathering: broad grime, streaks running down the sides, chipped edges ──
                if (_Wear > 0.001)
                {
                    float3 gp = pOS / _PanelScale;
                    float grime = fnoise3(gp * 0.55) * 0.6 + fnoise3(gp * 1.9 + 7.3) * 0.4;
                    albedo *= lerp(1.0, 0.74 + 0.50 * grime, 0.42 * _Wear);
                    glossK *= lerp(1.0, 0.5 + grime, 0.5 * _Wear);
                    if (!topFace)
                    {
                        float2 su = uv / _PanelScale;
                        float st = fnoise(float2(su.x * 7.0, su.y * 0.45 + 3.0));
                        st = smoothstep(0.52, 0.86, st) * (0.35 + 0.65 * fnoise(float2(su.x * 1.7, su.y * 2.3)));
                        st *= saturate(1.4 - fwidth(su.x) * 40.0);
                        half lum = dot(albedo, half3(0.3, 0.5, 0.2));
                        albedo = lerp(albedo, half3(0.36, 0.24, 0.17) * (0.35 + lum), st * 0.42 * _Wear);
                        glossK *= 1.0 - st * 0.5 * _Wear;
                    }
                    bare = max(bare, chipMask * _Wear);
                }

                // ── lit windows on marked walls ──
                half3 winEmis = 0;
                if (e > 0.05 && e < 0.25 && !topFace)
                {
                    float2 wp = uv / _WinSize.xy;
                    float2 wc = floor(wp), wf = frac(wp);
                    float wh = fhash(wc + 1.7);
                    float aw = max(fwidth(wp.x), fwidth(wp.y));
                    float box = smoothstep(0.22, 0.22 + aw, wf.x) * smoothstep(0.22, 0.22 + aw, 1.0 - wf.x) * smoothstep(0.30, 0.30 + aw, wf.y) * smoothstep(0.30, 0.30 + aw, 1.0 - wf.y);
                    float lit = step(0.52, wh);
                    float sharp = saturate(1.5 - aw * 3.0);
                    float amount = lerp(0.11, box * lit, sharp);          // far away: the average glow
                    winEmis = _WinColor.rgb * amount * _WinGlow * (0.6 + 0.8 * fhash(wc + 9.3));
                    albedo *= 1.0 - box * (1.0 - lit) * 0.5 * sharp;
                    // window frames stand slightly proud of the wall
                    slope += float2(wf.x < 0.5 ? 1.0 : -1.0, 0.0) * (smoothstep(0.16, 0.22, wf.x) - smoothstep(0.22, 0.28, wf.x) + smoothstep(0.72, 0.78, wf.x) - smoothstep(0.78, 0.84, wf.x)) * 0.35 * sharp;
                }

                // ── battle damage: overall wear as the hull fails ──
                half burn = 0;
                if (_Damage > 0.001 || _Heat > 0.001)
                {
                    float dn = fnoise3(pOS * _DmgScale) * 0.62 + fnoise3(pOS * _DmgScale * 3.3 + 4.1) * 0.38;
                    float th = 1.0 - _Damage * 0.78;
                    burn = smoothstep(th, th + 0.10, dn);
                    // scorched patches: paint burnt off to dark, sooty metal, mottled rather than flat
                    float char2 = fnoise3(pOS * _DmgScale * 9.0 + 2.0);
                    albedo = lerp(albedo, albedo * 0.22 + half3(0.012, 0.011, 0.011) * (0.5 + char2), burn * 0.9);
                    float rimb = burn * (1.0 - burn) * 4.0;
                    float flick = 0.7 + 0.3 * sin(_StarTime * 9.0 + dn * 40.0);
                    // embers along the edge of each patch, broken up so they never form a continuous outline
                    float brk = smoothstep(0.42, 0.72, fnoise3(pOS * _DmgScale * 6.0 + 21.0));
                    emis += hot * rimb * brk * (0.55 + 3.0 * _Heat) * flick;
                    // fine fractures that only glow where the hull is burnt or the ship is going up
                    float cr = fnoise3(pOS * _DmgScale * 2.1 + 13.0);
                    float crack = (1.0 - smoothstep(0.0, 0.014, abs(cr - 0.5))) * brk;
                    emis += hot * crack * (burn * 0.55 + _Heat * 2.6) * flick;
                    emis += hot * _Heat * _Heat * 0.35;
                }

                // ── battle damage: the hits themselves — breached plating, torn bare lip, soot halo, cooling glow ──
                float3 dN = 0;
                half hole = 0, soot = 0;
                {
                    float4 hp[8] = { _Hit0, _Hit1, _Hit2, _Hit3, _Hit4, _Hit5, _Hit6, _Hit7 };
                    float4 hh[8] = { _HitH0, _HitH1, _HitH2, _HitH3, _HitH4, _HitH5, _HitH6, _HitH7 };
                    for (int k = 0; k < 8; k++)
                    {
                        float r = hp[k].w;
                        if (r < 0.01) continue;
                        float3 dv = pOS - hp[k].xyz;
                        float d = length(dv) / r;
                        if (d > 2.6) continue;
                        float seed = hh[k].y;
                        float heat = hh[k].x;
                        float n1 = fnoise3(pOS * (2.3 / r) + seed);
                        float n2 = fnoise3(pOS * (7.5 / r) + seed * 1.7);
                        float dd = d + (n1 - 0.5) * 0.62 + (n2 - 0.5) * 0.2;
                        float core = 1.0 - smoothstep(0.36, 0.50, dd);
                        float lip = smoothstep(0.34, 0.47, dd) * (1.0 - smoothstep(0.50, 0.64, dd));
                        float halo = 1.0 - smoothstep(0.45, 2.2, dd + (n2 - 0.5) * 0.5);
                        hole = max(hole, core);
                        bare = max(bare, lip * 0.8);
                        soot = max(soot, halo * (0.35 + 0.65 * halo));
                        float3 tdir = dv - nOS * dot(dv, nOS);
                        float tl = length(tdir);
                        if (tl > 1e-4) dN -= (tdir / tl) * (lip * 1.1 + core * 0.3);
                        float ember = smoothstep(0.52, 0.86, fnoise3(pOS * (10.0 / r) + float3(seed, _StarTime * 0.7, 0)));
                        float pulse = 0.75 + 0.25 * sin(_StarTime * 7.0 + seed * 9.0 + n2 * 20.0);
                        emis += hot * (lip * heat * heat * 6.0 * pulse + core * ember * (0.35 + 3.0 * heat) + halo * heat * heat * 0.5);
                        emis += half3(1.0, 0.8, 0.5) * core * heat * heat * heat * 4.0;
                    }
                }
                albedo = lerp(albedo, albedo * 0.07 + 0.003, soot * 0.95);
                albedo = lerp(albedo, half3(0.26, 0.27, 0.29), bare * 0.85);
                {
                    // inside a breach: dark frames and decks
                    float ribs = max(step(0.86, frac(uv.x / max(0.6, _PanelScale * 0.16))), step(0.9, frac(uv.y / max(0.5, _PanelScale * 0.12))));
                    albedo = lerp(albedo, half3(0.02, 0.019, 0.02) + ribs * 0.035, hole);
                }
                winEmis *= (1.0 - soot) * (1.0 - hole);
                emis += winEmis;
                glossK = lerp(glossK, 1.5, bare) * (1.0 - hole) * (1.0 - soot * 0.9);

                float3 nB = normalize(nOS - (T * slope.x + B * slope.y) * _Bump + dN * 0.55);
                half3 N = normalize(TransformObjectToWorldNormal(nB));
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                float4 sc = TransformWorldToShadowCoord(i.positionWS);
                half gl = _Gloss * glossK * (1.0 - burn);
                half3 col = StarLight(albedo, N, i.positionWS, screenUV, sc, gl, _Shine * (0.7 + 0.6 * glossK), _Rim);
                half3 V = normalize(GetWorldSpaceViewDir(i.positionWS));
                {
                    // a little of the sky and the planet in the paint
                    half3 R = reflect(-V, N);
                    half fres = pow(1.0 - saturate(dot(N, V)), 5.0);
                    half3 env = lerp(_StarAmbGround.rgb, _StarAmbSky.rgb, R.y * 0.5 + 0.5) * 2.4
                              + _StarFillCol.rgb * pow(saturate(dot(R, _StarFillDir.xyz) * 0.5 + 0.5), 3.0) * 3.0;
                    half F = lerp(0.03 + 0.30 * bare, 1.0, fres);
                    col += env * F * saturate(gl * 1.6);
                }
                if (_Glass > 0.5)
                {
                    half fr = pow(1.0 - saturate(dot(N, V)), 2.5);
                    col += (_StarAmbSky.rgb * 3.0 + _StarRimCol.rgb) * fr * 0.8;
                }
                half em = saturate((e - 0.3) / 0.6);
                col = lerp(col, albedo * _Emission, em * (1.0 - hole));
                col += emis;
                col = lerp(col, _FlashColor.rgb * 3.0, _Flash);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            struct V2 { float4 positionCS : SV_POSITION; float3 positionOS : TEXCOORD0; };
            V2 vert(Attributes v)
            {
                V2 o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 pWS = TransformObjectToWorld(v.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(v.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 L = normalize(_LightPosition - pWS);
            #else
                float3 L = _LightDirection;
            #endif
                float4 cs = TransformWorldToHClip(ApplyShadowBias(pWS, nWS, L));
            #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
            #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                o.positionCS = cs;
                o.positionOS = v.positionOS.xyz;
                return o;
            }
            half4 frag(V2 i) : SV_Target
            {
                StarClip(i.positionOS);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct V2 { float4 positionCS : SV_POSITION; float3 positionOS : TEXCOORD0; };
            V2 vert(Attributes v)
            {
                V2 o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.positionOS = v.positionOS.xyz;
                return o;
            }
            half4 frag(V2 i) : SV_Target { StarClip(i.positionOS); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct V2 { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; float3 positionOS : TEXCOORD1; };
            V2 vert(Attributes v)
            {
                V2 o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionOS = v.positionOS.xyz;
                return o;
            }
            half4 frag(V2 i) : SV_Target { StarClip(i.positionOS); return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}

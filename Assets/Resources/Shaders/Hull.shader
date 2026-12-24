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
        _Lift ("Light on the shaded side", Float) = 1
        _Damage ("Damage", Range(0,1)) = 0
        _Heat ("Heat", Range(0,1)) = 0
        _DmgScale ("Damage noise scale", Float) = 0.03
        _Flash ("Flash", Range(0,1)) = 0
        _FlashColor ("Flash colour", Color) = (1,1,1,1)
        _ClipZ ("Clip plane z (object)", Float) = 0
        _ClipSign ("Clip side (0 off)", Float) = 0
        _Burn ("Eaten by the fire, 0 whole .. 1 gone (x), 1 / longest half (y)", Vector) = (0, 0, 0, 0)
        _Glass ("Glass", Float) = 0
        _Wear ("Weathering", Range(0,1)) = 1
        _Bump ("Plate relief", Float) = 1
        _Local ("Takes local lights", Float) = 1
        _BlastDir ("Cockpit flash (dir, strength)", Vector) = (0,1,0,0)
        _BlastCol ("Cockpit flash colour", Color) = (1,0.7,0.4,1)
        _Metal ("Bare metal (brass, steel)", Range(0,1)) = 0
        _Room ("Reflects the bridge's windows", Float) = 0
        _Hall ("Mirrors the launch hall", Float) = 1
        _Wood ("Timber decks", Float) = 1
        [NoScaleOffset] _Detail ("Chips, grime, brushing", 2D) = "gray" {}
        _DetK ("Detail: tiles per metre, chips, grime, brushing", Vector) = (0, 0, 0, 0)
        [NoScaleOffset] _Livery ("Painted skin atlas (small craft)", 2D) = "white" {}
        _LivK ("Livery: 1 / tile size (m), on, texel, relief", Vector) = (0, 0, 0, 0)
        _LivO ("Livery: model offset", Vector) = (0, 0, 0, 0)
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
        _Wire ("Wires: never thinner than a pixel, coverage for the rest", Float) = 0
        [HideInInspector] _Eng0 ("Engine: side, height, mouth, radius", Vector) = (0,0,0,0)
        [HideInInspector] _Eng1 ("Engine", Vector) = (0,0,0,0)
        [HideInInspector] _Eng2 ("Engine", Vector) = (0,0,0,0)
        [HideInInspector] _EngCol ("Light of the engines' flames", Vector) = (0,0,0,0)
    }

    HLSLINCLUDE
    #include "StarCommon.hlsl"

    CBUFFER_START(UnityPerMaterial)
        half4 _Color, _WinColor, _FlashColor;
        float4 _WinSize;
        float _PanelScale, _PanelAmt, _WinGlow, _Emission, _Gloss, _Shine, _Rim, _Damage, _Heat, _DmgScale, _Flash, _ClipZ, _ClipSign, _Glass, _Cull, _Wire;
        float _Wear, _Bump, _Local;
        float4 _Burn;
        float4 _BlastDir; half4 _BlastCol;
        float _Metal, _Room, _Wood, _Hall, _Lift;
        float4 _DetK, _LivK, _LivO;
        float4 _Hit0, _Hit1, _Hit2, _Hit3, _Hit4, _Hit5, _Hit6, _Hit7;          // xyz centre (object space), w radius (0 = none)
        float4 _HitH0, _HitH1, _HitH2, _HitH3, _HitH4, _HitH5, _HitH6, _HitH7;  // x heat 1→0, y seed, zw which way the plating faced
        float4 _Eng0, _Eng1, _Eng2, _EngCol;        // engines: |x|, y, z of the nozzle's mouth, radius (object space, both sides alike; radius 0 = none); the light of their flames
    CBUFFER_END

    TEXTURE2D(_Detail); SAMPLER(sampler_Detail);
    TEXTURE2D(_Livery); SAMPLER(sampler_Livery);
    // battle damage (Tools/damage, Mats.cs): what the channels mean is told there
    TEXTURE2D_ARRAY(_StarBreachA); SAMPLER(sampler_StarBreachA);
    TEXTURE2D_ARRAY(_StarBreachB);
    TEXTURE2D_ARRAY(_StarInside);
    TEXTURE2D(_StarScorch); SAMPLER(sampler_StarScorch);
    // lamps of an interior (Bridge.cs): xyz + reach, colour
    float4 _StarLampPos[8]; half4 _StarLampCol[8]; float _StarLampN;
    half4 _StarRoomAmb;         // light scattered about the room

    struct Attributes
    {
        float4 positionOS : POSITION;
        float3 normalOS : NORMAL;
        half4 color : COLOR;
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };

    float _StarSamples;         // samples per pixel (Gfx)
    // Rails, stays and lattice bars (_Wire) keep a pixel's width however far away they are, pushed out along their round normals; to make up for it only
    // a share of the samples is covered. The vertex colour tells their radius: e x 255 = 4 + radius / 0.04 m.
    float3 StarWire(float3 pWS, float3 nWS, half a, out half cover)
    {
        cover = 1.0;
        if (_Wire < 0.5) return pWS;
        float r = max(1.0, (1.0 - a) * 255.0 - 4.0) * 0.04;
        float need = abs(mul(UNITY_MATRIX_V, float4(pWS, 1.0)).z) / (abs(UNITY_MATRIX_P._m11) * _ScaledScreenParams.y);       // half a pixel out there
        if (r >= need) return pWS;
        cover = _StarSamples > 1.5 ? max(r / need, 0.56 / _StarSamples) : 1.0;
        return pWS + nWS * (need - r);
    }

    // Only the STAR_SPLIT variant (a ship breaking in two) may discard: discarding defeats the GPU's hidden-surface removal.
    // the last of her: the fire eats its way from the break to both ends. What is left here, below 0 nothing
    float StarLeft(float3 p)
    {
        float n = fnoise3(p * _DmgScale * 2.2 + 5.3) * 0.62 + fnoise3(p * _DmgScale * 7.0 + 1.9) * 0.38;
        return abs(p.z - _ClipZ) * _Burn.y * 0.62 + n * 0.50 + 0.04 - _Burn.x * 1.20;
    }
    void StarClip(float3 pOS)
    {
    #if defined(STAR_SPLIT)
        if (_Burn.x > 0.0) clip(StarLeft(pOS));
        float jag = (fnoise(pOS.xy * 0.09) - 0.5) * 26.0 + (fnoise(pOS.xy * 0.4) - 0.5) * 6.0;
        clip((pOS.z - _ClipZ + jag) * _ClipSign);
    #endif
    }
    // colour and strength of hot steel: 0 cold, 0.3 a dull red, 0.6 orange, 1 nearly white
    half3 StarHot(half t)
    {
        t = clamp(t, 0.0, 1.4);
        return half3(pow(t, 1.6) * 3.0, pow(t, 2.8) * 1.25, pow(t, 4.6) * 0.40);
    }
    // a direction folded into two numbers (Views.cs: Oct)
    float3 StarOct(float2 e)
    {
        float3 v = float3(e, 1.0 - abs(e.x) - abs(e.y));
        float t = saturate(-v.z);
        v.x += v.x >= 0.0 ? -t : t; v.y += v.y >= 0.0 ? -t : t;
        return normalize(v);
    }
    // Fittings (railings, pipes, straps, scuttles …: renderers that Views.cs has marked with a rendering layer) are gone where a shell struck: a corner that lies there
    // is no number any more, and the triangle is not drawn. The no-number comes from outside, for a compiler might reason it away.
    float _StarNaN;
    float4 StarStand(float4 cs, float3 p)
    {
        if ((asuint(unity_RenderingLayer.x) & 0x100u) == 0u) return cs;
        float4 hp[8] = { _Hit0, _Hit1, _Hit2, _Hit3, _Hit4, _Hit5, _Hit6, _Hit7 };
        float rag = 0.84 + 0.30 * frac(dot(floor(p * 1.3), float3(0.37, 0.61, 0.83)));
        bool gone = false;
        for (int k = 0; k < 8; k++) { float3 d = p - hp[k].xyz; float r = hp[k].w * rag; gone = gone || (hp[k].w > 0.01 && dot(d, d) < r * r); }
        return gone ? float4(_StarNaN, _StarNaN, _StarNaN, _StarNaN) : cs;
    }
    #define STAR_TURN(p) float2((p).x * cs + (p).y * sn, (p).y * cs - (p).x * sn)
    // the flames of her engines light up what stands round them: each flame a glowing rod astern of its nozzle
    float StarEngines(float3 p, float3 n)
    {
        float4 en[3] = { _Eng0, _Eng1, _Eng2 };
        float sum = 0;
        for (int k = 0; k < 3; k++)
        {
            float r = en[k].w;
            if (r < 0.001) continue;
            float3 d = float3(p.x < 0.0 ? -en[k].x : en[k].x, en[k].y, clamp(p.z, en[k].z - r * 5.0, en[k].z - r * 0.35)) - p;
            float dd = max(dot(d, d), 1e-6), q = dd / (r * r), f = saturate(1.0 - q / 200.0);
            sum += saturate(dot(n, d) * rsqrt(dd) * 0.88 + 0.12) * f * f / (0.6 + q * 0.5);
        }
        return sum;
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
            AlphaToMask [_Wire]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_instancing
            #pragma multi_compile_local _ STAR_SPLIT

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                centroid half4 color : TEXCOORD1;          // (centroid: never read outside the triangle at its edges, or they sparkle under multisampling)
                float3 positionOS : TEXCOORD2;
                centroid half3 normalOS : TEXCOORD3;
                half cover : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                float3 pWS = StarWire(TransformObjectToWorld(v.positionOS.xyz), TransformObjectToWorldNormal(v.normalOS), v.color.a, o.cover);
                o.positionWS = pWS;
                o.positionCS = StarStand(TransformWorldToHClip(pWS), v.positionOS.xyz);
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
                half3 eaten = 0;
            #if defined(STAR_SPLIT)
                if (_Burn.x > 0.0) { float left = max(StarLeft(pOS), 0.0); eaten = half3(1.0, 0.34, 0.06) * (exp(-left * 9.0) * 2.2) + half3(1.0, 0.80, 0.48) * (exp(-left * 34.0) * 6.0); }
            #endif
                float3 dpx = ddx(pOS), dpy = ddy(pOS);
                if (!IS_FRONT_VFACE(face, true, false))
                {
                    // inside her, where she has broken: the frames of the far side against the fire
                    bool flat = abs(i.normalOS.y) > 0.7; float bs = _DmgScale * 0.62;
                    float2 bq = (flat ? pOS.zx : pOS.zy) * bs;
                    float2 bm = abs(frac(bq) * 2.0 - 1.0);
                    half4 bc = SAMPLE_TEXTURE2D_ARRAY_GRAD(_StarInside, sampler_StarBreachA, bm, 1.0, (flat ? dpx.zx : dpx.zy) * (bs * 2.0), (flat ? dpy.zx : dpy.zy) * (bs * 2.0));
                    half n = fnoise3(pOS * (_DmgScale * 3.2) + float3(0, _StarTime * 0.4, 0));
                    half3 inner = StarHot(saturate(bc.b * 0.55 + 0.16 + 0.45 * n) * (0.55 + 0.55 * _Heat));
                    inner = lerp(inner, half3(1.0, 0.40, 0.10) * (0.07 + 0.30 * n) * bc.a, max(bc.r, bc.g));
                    return half4(inner * saturate(_Heat * 2.0 + 0.35) + eaten, 1);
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

                // ── painted skin of the small craft: an atlas projected from above, from below and from both sides (livery.py) ──
                if (_LivK.y > 0.5)
                {
                    float3 lp = pOS + _LivO.xyz, dx = ddx(pOS), dy = ddy(pOS);
                    float2 q, gx, gy, o;
                    if (an.x > max(an.y, an.z) * 0.95)
                    {
                        float s = nOS.x > 0.0 ? 1.0 : -1.0;                           // each side reads the right way round
                        q = float2(lp.z * s, lp.y); gx = float2(dx.z * s, dx.y); gy = float2(dy.z * s, dy.y);
                        o = float2(s > 0.0 ? 0.5 : 0.0, 0.0); T = float3(0, 0, s); B = float3(0, 1, 0);
                    }
                    else { q = lp.xz; gx = dx.xz; gy = dy.xz; o = float2(nOS.y > 0.0 ? 0.0 : 0.5, 0.5); T = float3(1, 0, 0); B = float3(0, 0, 1); }
                    float2 luv = saturate(q * _LivK.x + 0.5) * 0.5 + o;
                    gx *= _LivK.x * 0.5; gy *= _LivK.x * 0.5;
                    half4 lv = SAMPLE_TEXTURE2D_GRAD(_Livery, sampler_Livery, luv, gx, gy);
                    albedo *= lv.rgb;
                    half hx = SAMPLE_TEXTURE2D_GRAD(_Livery, sampler_Livery, luv + float2(_LivK.z, 0), gx, gy).a, hy = SAMPLE_TEXTURE2D_GRAD(_Livery, sampler_Livery, luv + float2(0, _LivK.z), gx, gy).a;
                    slope += float2(hx - lv.a, hy - lv.a) * _LivK.w;
                }

                // timber deck: planks instead of plates
                half wood = (_Wood > 0.5 && topFace && nOS.y > 0.0) ? saturate((albedo.r - albedo.b * 1.45) * 12.0) : 0.0;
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
                {
                    // (posts, pipes and rails are rolled or drawn, not plated: where the surface curves tightly there are no plates)
                    float curv = length(fwidth(nOS)) / max(length(fwidth(pOS)), 1e-4);
                    pamt *= saturate(1.6 - curv * _PanelScale * 0.22);
                }
                float chipMask = 0;
                float frame1 = 9.0, frame2 = 9.0, joint = 1.0;               // how far from the frames and stringers behind the plating, in panel lengths
                float px = max(length(ddx(pOS)), length(ddy(pOS)));          // a pixel, in metres
                if (pamt > 0.001)
                {
                    float2 ps = topFace ? float2(1.3, 2.3) : float2(4.4, 0.92);          // long strakes along the sides
                    float2 p1 = uv / (_PanelScale * ps);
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
                    float2 d1 = min(f1, 1.0 - f1) * ps, d2 = min(f2, 1.0 - f2) * ps / 3.0;           // from the plate's edges, in panel lengths: every joint is as wide as the next
                    float e1 = min(d1.x, d1.y), e2 = min(d2.x, d2.y), au = px / _PanelScale * 1.5;
                    float line1 = 1.0 - smoothstep(0.0075, 0.0075 + au, e1);
                    float line2 = 1.0 - smoothstep(0.0043, 0.0043 + au, e2);
                    float tone = 1.0 + ((h1 - 0.5) * 0.07 * vis1 + (h2 - 0.5) * 0.045 * vis2 + (fhash(float2(c2.y, 21.7)) - 0.5) * 0.085 * vis2) * pamt;
                    tone *= 1.0 - (line1 * 0.17 * vis1 + line2 * 0.055 * vis2) * pamt;
                    // a few service hatches / darker inset panels
                    float room = step(0.5, _Room);                                       // (indoors the plates are all of one paint)
                    float hatch = step(0.93, h2) * vis2 * (1.0 - room);
                    tone *= 1.0 - hatch * 0.15 * pamt;
                    albedo *= tone;
                    // groove relief: the plate edge rolls into the seam; each plate also sits at its own slight angle
                    float2 g1 = (1.0 - smoothstep(0.0, 0.026, d1)) * sign(0.5 - f1);
                    float2 g2 = (1.0 - smoothstep(0.0, 0.0123, d2)) * sign(0.5 - f2);
                    slope += (g1 * 0.24 * vis1 + g2 * 0.10 * vis2) * pamt;
                    slope += (float2(fhash(c1 + 2.9), fhash(c1 + 8.3)) - 0.5) * 0.055 * vis1 * pamt;
                    slope += (float2(fhash(c2 + 1.3), fhash(c2 + 6.1)) - 0.5) * 0.03 * vis2 * pamt;
                    // years of sea and gunfire: every plate is pressed in a little between its frames, some more than others
                    float2 dent = f2 * 2.0 - 1.0;
                    slope += dent * (1.0 - dent.yx * dent.yx) * (0.055 + 0.185 * h2 * h2) * vis2 * pamt * (1.0 - 0.8 * room);
                    glossK *= 1.0 + (lerp(0.5, h1, vis1) - 0.5) * lerp(0.56, 0.12, room) + hatch * 0.35;
                    frame1 = lerp(9.0, e1, vis1); frame2 = lerp(9.0, e2, vis2); joint = 1.0 - line1 * 0.45 * vis1 - line2 * 0.2 * vis2;
                    // paint chipped back to metal along the seams
                    float cn = fnoise(p2 * 9.0 + 3.7);
                    float worn = smoothstep(0.60, 0.78, fnoise3(pOS / _PanelScale * 0.8 + 31.0));                     // only here and there
                    chipMask = smoothstep(0.70, 0.86, cn) * (1.0 - smoothstep(0.0046, 0.0184, e2)) * vis2 * pamt * 0.45 * worn;
                }

                // ── weathering: broad grime, streaks running down the sides, chipped edges ──
                if (_Wear > 0.001)
                {
                    float3 gp = pOS / _PanelScale;
                    float grime = fnoise3(gp * 0.55) * 0.6 + fnoise3(gp * 1.9 + 7.3) * 0.4;
                    albedo *= lerp(1.0, 0.74 + 0.50 * grime, (_Local < 0.5 ? 0.42 : 0.22) * _Wear);          // (soft clouds of tone look like plaster: on steel dirt runs and collects at the seams)
                    glossK *= lerp(1.0, 0.35 + 1.3 * grime, 0.6 * _Wear);
                    if (!topFace)
                    {
                        // runs of rust and soot: each starts at a seam, thin, and thins out on its way down; most are short
                        float2 su = uv / _PanelScale;
                        const float SEAM = 0.92 / 3.0, COL = 0.105;
                        float2 runs = 0;
                        float row0 = floor(su.y / SEAM) + 1.0;
                        for (int j = 0; j < 3; j++)
                        {
                            float row = row0 + j;
                            float q = su.x / COL + frac(row * 0.618) * 7.0;
                            float h = fhash(float2(floor(q), row * 1.31 + 0.7));
                            float ha = frac(h * 91.7), hb = frac(h * 37.3), hc = frac(h * 153.1);
                            float d = row * SEAM - su.y;                                     // so far below its seam
                            float len = SEAM * (0.30 + 2.6 * ha * ha * ha);
                            float fade = exp(-d / len * 1.9);
                            float wide = (0.07 + 0.20 * hb) * (0.45 + 0.55 * fade);
                            float x = abs(frac(q) - (0.3 + 0.4 * hc)) / wide;
                            float run = step(0.60, h) * saturate(1.0 - x) * fade * saturate(d / (SEAM * 0.05) + 0.25);
                            runs += hb > 0.45 ? float2(run, 0) : float2(0, run);
                        }
                        runs *= saturate(1.5 - fwidth(su.x) * (1.6 / COL)) * (0.45 + 0.75 * fnoise(float2(su.x * 21.0, su.y * 3.0)));
                        half lum = dot(albedo, half3(0.3, 0.5, 0.2));
                        albedo = lerp(albedo, half3(0.40, 0.235, 0.14) * ((_Local < 0.5 ? 0.02 : 0.35) + lum), saturate(runs.x) * 0.62 * _Wear);      // (indoors rust never outshines the paint)
                        albedo *= 1.0 - saturate(runs.y) * 0.46 * _Wear;
                        glossK *= 1.0 - saturate(runs.x + runs.y) * 0.5 * _Wear;
                    }
                    bare = max(bare, chipMask * _Wear);
                }

                // ── photographed wear (ambientCG scans): paint chipped and scratched to metal, grime, brushing ──
                if (_DetK.x > 0.0)
                {
                    half3 dt = SAMPLE_TEXTURE2D(_Detail, sampler_Detail, uv * _DetK.x).rgb;
                    dt.g = lerp(dt.g, SAMPLE_TEXTURE2D(_Detail, sampler_Detail, uv.yx * (_DetK.x * 0.283) + float2(0.37, 0.61)).g, 0.45);      // and once more, broad: no two tiles look the same
                    bare = max(bare, dt.r * _DetK.y * (1.0 - wood));
                    albedo *= lerp(1.0, 0.58 + 0.84 * dt.g, _DetK.z);
                    glossK *= lerp(1.0, 0.45 + 1.10 * dt.g, _DetK.z) * lerp(1.0, 0.72 + 0.56 * dt.b, _DetK.w);
                }

                // ── lit windows on marked walls ──
                half3 winEmis = 0;
                if (e > 0.05 && e < 0.25 && !topFace)
                {
                    // scuttles: small round lights in brass-dark rims, a lamp under the deckhead behind the glass
                    float2 wp = uv / _WinSize.xy;
                    float2 wc = floor(wp), wf = (frac(wp) - 0.5) * _WinSize.xy;
                    float rad = _WinSize.x * 0.092, rr = length(wf) / rad;
                    float aw = max(length(ddx(uv)), length(ddy(uv))) / rad;               // a pixel, in scuttles
                    float wh = fhash(wc + 1.7);
                    float lit = step(0.56, wh) * (_Damage > 0.45 ? step(_Damage * 1.15 - 0.42, fhash(wc + floor(_StarTime * 3.0 + wh * 9.0) * 0.37)) : 1.0);       // a failing ship's lights flicker and go out
                    float sharp = e < 0.10 ? 0.0 : saturate(1.7 - aw * 0.75);
                    float disc = 1.0 - smoothstep(1.0 - min(aw, 0.6), 1.0 + aw, rr);
                    float3 vT = normalize(TransformWorldToObjectDir(GetWorldSpaceViewDir(i.positionWS)));
                    float2 par = float2(dot(vT, T), dot(vT, B)) / max(dot(vT, nOS), 0.25);
                    float2 q = wf / rad - par * 0.55;
                    float lamp = 0.42 + 1.25 * exp(-dot(q - float2(0.0, 0.9), q - float2(0.0, 0.9)) * 0.9);
                    float amount = lerp(e < 0.10 ? saturate(aw * 0.5 - 0.6) * 0.030 : 0.040, disc * lit * lamp * 1.7, sharp);          // far away: the average glow
                    winEmis = _WinColor.rgb * amount * _WinGlow * (0.55 + 0.9 * fhash(wc + 9.3));
                    if (_Heat > 0.01)
                    {
                        // a dying ship: the fire within stands behind them
                        half fk = fnoise(float2(wc.x * 3.7 + _StarTime * 4.0, wc.y * 2.3 - _StarTime * 2.6));
                        winEmis = lerp(winEmis, half3(1.0, 0.27, 0.035) * (lerp(0.05, disc * step(0.25, wh), sharp) * _WinGlow * (0.25 + 2.4 * fk * fk)), saturate(_Heat * 3.0));
                    }
                    albedo *= 1.0 - disc * 0.85 * sharp;
                    float ring = smoothstep(0.98, 1.12, rr) * (1.0 - smoothstep(1.36, 1.55, rr)) * sharp;
                    albedo *= 1.0 - ring * 0.30;
                    slope += normalize(wf + 1e-4) * ring * (rr < 1.25 ? 0.55 : -0.55);
                }

                // ── battle damage: the hits themselves (Tools/damage/breach.py) — plating torn open and folded back, broken frames and fire behind it, soot blown outward ──
                float3 dN = 0;
                half hole = 0, soot = 0, steel = 0, tone = 0.5, sky = 1.0, hotT = 0;
                half3 inA = 0, inE = 0;                    // what is seen through the breaches
                float hurtHeat = 0;
                float hurt = 0;                            // how near a breach: there she burns first
                {
                    float4 hp[8] = { _Hit0, _Hit1, _Hit2, _Hit3, _Hit4, _Hit5, _Hit6, _Hit7 };
                    float4 hh[8] = { _HitH0, _HitH1, _HitH2, _HitH3, _HitH4, _HitH5, _HitH6, _HitH7 };
                    float3 vO = normalize(TransformWorldToObjectDir(GetWorldSpaceViewDir(i.positionWS)));
                    for (int k = 0; k < 8; k++)
                    {
                        float r = hp[k].w;
                        if (r < 0.01) continue;
                        float3 dv = (pOS - hp[k].xyz) / r;
                        float dd = dot(dv, dv);
                        if (dd > 30.0) continue;
                        hurt = max(hurt, exp(-max(sqrt(dd) - 0.9, 0.0) * 0.75));
                        hurtHeat += hh[k].x * exp(-max(sqrt(dd) - 0.7, 0.0) * 1.5) * 1.5;
                        float3 wn = StarOct(hh[k].zw);                                        // the way the plating faced where it was hit; T level, B up
                        float3 Tw = normalize(abs(wn.y) > 0.8 ? float3(0, 0, 1) - wn * wn.z : float3(wn.z, 0, -wn.x)), Bw = cross(wn, Tw);
                        float2 q = float2(dot(dv, Tw), dot(dv, Bw));
                        // round an edge (the side is hit, and the deck above it is torn too) the picture is folded over: what lies on the other face counts on from the edge
                        float2 nq = float2(dot(nOS, Tw), dot(nOS, Bw));
                        float deep = -dot(dv, wn), facing = dot(nOS, wn), nl = length(nq);
                        float fold = deep > 0.0 ? smoothstep(0.35, 0.80, nl) * saturate(facing * 6.0 + 1.6) : 0.0;
                        float2 over = nq * (fold / max(nl, 1e-3));
                        q += over * deep;
                        if (max(abs(q.x), abs(q.y)) >= 2.2) continue;
                        float off = abs(deep), seed = hh[k].y, heat = hh[k].x;
                        half lay = max(saturate(facing * 2.0 - 0.5), fold) * saturate(2.4 - off * 2.2);        // on the plating that was hit; what stands about it takes only the soot
                        // the picture's axes laid into this face
                        float3 hv = (wn + nOS) / max(1.0 + facing, 0.4), Tf = Tw - hv * nq.x, Bf = Bw - hv * nq.y;
                        float kind = floor(frac(seed * 3.17) * 3.999), cs, sn;
                        sincos(seed * 2.4, sn, cs);                                           // every breach turned its own way
                        float2 gx = (float2(dot(dpx, Tw), dot(dpx, Bw)) - over * dot(dpx, wn)) * (0.5 / 2.2 / r), gy = (float2(dot(dpy, Tw), dot(dpy, Bw)) - over * dot(dpy, wn)) * (0.5 / 2.2 / r);
                        float2 rx = STAR_TURN(gx), ry = STAR_TURN(gy);
                        half4 a = SAMPLE_TEXTURE2D_ARRAY_GRAD(_StarBreachA, sampler_StarBreachA, STAR_TURN(q) * (0.5 / 2.2) + 0.5, kind, rx, ry);
                        half4 b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_StarBreachB, sampler_StarBreachA, STAR_TURN(q) * (0.5 / 2.2) + 0.5, kind, rx, ry);
                        half h = a.a * lay, st = b.r * lay;
                        // the plate: its shape, bare steel, soot, how much light gets in between the tongues
                        half2 nt = a.rg * 2.0 - 1.0;
                        nt /= max(sqrt(saturate(1.0 - dot(nt, nt))), 0.28);
                        dN += (Tf * (nt.x * cs - nt.y * sn) + Bf * (nt.x * sn + nt.y * cs)) * lay;
                        tone = lerp(tone, b.a, st * (1.0 - a.a)); steel = max(steel, st);
                        soot = max(soot, b.g * saturate(1.5 - off * 0.6) * (0.55 + 0.45 * lay));
                        sky = min(sky, lerp(1.0, a.b, lay));
                        // heat: hottest at the thin torn edges, cooling from the plate toward them
                        half warm = pow(saturate(heat * 1.6), 0.8);
                        half nip = smoothstep(0.42, 0.70, fnoise(q * 3.1 + seed * 7.0) * 0.65 + fnoise(q * 8.3 + seed) * 0.35);         // steel holds its heat unevenly: thin tongues still glow, the thick plate between them is grey again
                        hotT = max(hotT, lerp(0.16, 1.0, max(nip, saturate(heat * 6.0 - 5.0))) * ((b.b * b.b * (0.35 + 0.95 * heat) + 0.30 * heat * exp(-max(length(q) - 0.55, 0.0) * 4.0) * b.r) * (0.55 + 0.95 * b.a) * warm - 0.10 * (1.0 - heat)) * lay);
                        if (h > 0.004)
                        {
                            // through the opening: the cut edge of the plate, frames and stringers under it, decks and pipes, and what burns at the far side, each at its own depth
                            float2 par = float2(dot(vO, Tf), dot(vO, Bf)) / max(lerp(dot(vO, wn), dot(vO, nOS), fold), 0.05);
                            par /= max(1.0, length(par) / 1.5);
                            half rim = 1.0 - SAMPLE_TEXTURE2D_ARRAY_GRAD(_StarBreachA, sampler_StarBreachA, STAR_TURN(q - par * 0.075) * (0.5 / 2.2) + 0.5, kind, rx, ry).a;
                            float side = frac(seed * 5.71) < 0.5 ? -1.0 : 1.0;                 // (the inside stays level; half of them are mirrored)
                            float2 m = float2(side, 1.0) * (0.5 / 2.2), mx = gx * float2(side, 1.0), my = gy * float2(side, 1.0);
                            float2 q3 = q - par;
                            half4 c1 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_StarInside, sampler_StarBreachA, (q - par * 0.17) * m + 0.5, kind, mx, my);
                            half c1b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_StarInside, sampler_StarBreachA, (q - par * 0.215) * m + 0.5, kind, mx, my).r;
                            half4 c2 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_StarInside, sampler_StarBreachA, (q - par * 0.46) * m + 0.5, kind, mx, my);
                            half c2b = SAMPLE_TEXTURE2D_ARRAY_GRAD(_StarInside, sampler_StarBreachA, (q - par * 0.51) * m + 0.5, kind, mx, my).g;
                            half c3 = SAMPLE_TEXTURE2D_ARRAY_GRAD(_StarInside, sampler_StarBreachA, q3 * m + 0.5, kind, mx, my).b;
                            half l1 = SAMPLE_TEXTURE2D_ARRAY_LOD(_StarInside, sampler_StarBreachA, (q - par * 0.29) * m + 0.5, kind, 4.6).b;      // the glow of the fire on them
                            half l2 = SAMPLE_TEXTURE2D_ARRAY_LOD(_StarInside, sampler_StarBreachA, (q - par * 0.56) * m + 0.5, kind, 4.6).b;
                            half fl = fnoise(float2(q3.x * 2.6 + seed, q3.y * 2.1 - _StarTime * 0.8));
                            fl = 0.10 + 1.7 * smoothstep(0.42, 0.80, fl) * (0.7 + 0.5 * fnoise(float2(q3.x * 9.0 - seed, q3.y * 6.0 - _StarTime * 2.4)));                          // it burns in one or two places, the rest is dark
                            half big = max(saturate(r * 0.17 - 0.3), heat);                        // (a small hole goes dark once it has cooled)
                            half3 shut = exp(-max(float3(length(q - par * 0.17), length(q - par * 0.46), length(q3)) - 0.75, 0.0) * 1.6);       // behind the plate it is dark
                            half3 E = StarHot(c3 * fl * big * (0.42 + 0.70 * heat) * shut.z), A = 0;
                            half w1 = l1 * big * (0.5 + heat) * sqrt(fl), w2 = l2 * big * (0.5 + heat) * sqrt(fl);
                            const half3 fc = half3(1.0, 0.40, 0.10), iron = half3(0.106, 0.102, 0.100);
                            E = lerp(E, fc * (w2 * 0.30), c2b); A = lerp(A, iron * (0.05 * shut.y), c2b);
                            E = lerp(E, fc * (w2 * c2.a * c2.a * 0.62), c2.g); A = lerp(A, iron * (c2.a * (0.25 + 1.1 * c2.a) * 0.18 * shut.y), c2.g);
                            E = lerp(E, fc * (w1 * 0.30), c1b); A = lerp(A, iron * (0.09 * shut.x), c1b);
                            E = lerp(E, fc * (w1 * c1.a * c1.a * 0.62), c1.r); A = lerp(A, iron * (c1.a * (0.25 + 1.1 * c1.a) * 0.38 * shut.x), c1.r);
                            E = lerp(E, StarHot(((0.55 + 0.5 * b.a) * heat * 1.25 - 0.12 * (1.0 - heat)) * lerp(0.25, 1.0, nip)), rim); A = lerp(A, half3(0.105, 0.100, 0.098) * (0.4 + b.a), rim);
                            inA = lerp(inA, A, h); inE = lerp(inE, E, h);
                            hole = max(hole, h);
                        }
                    }
                }

                // ── … and the wear of a failing hull (scorch.py): paint burnt off between the frames first, embers along the edge of each patch, plates that glow, holes eaten through ──
                half burn = 0;
                if (_Damage > 0.001 || _Heat > 0.001)
                {
                    float3 pd = pOS * _DmgScale;
                    float2 su = uv * _DmgScale;
                    half4 s1 = SAMPLE_TEXTURE2D(_StarScorch, sampler_StarScorch, su * 1.1), s2 = SAMPLE_TEXTURE2D(_StarScorch, sampler_StarScorch, su.yx * 0.41 + float2(0.37, 0.61));
                    float dn = fnoise3(pd) * 0.62 + fnoise3(pd * 3.3 + 4.1) * 0.38;
                    float db = dn + (s1.r * 0.62 + s2.r * 0.38 - 0.5) * 0.34 + (smoothstep(0.0, 0.10, frame1) * 0.6 + smoothstep(0.0, 0.05, frame2) * 0.4 - 0.8) * 0.045 + hurt * 0.28;
                    float th = 1.06 - _Damage * 0.90;
                    burn = smoothstep(th, th + 0.035, db);
                    // smoked, then browned, then black with ash and rust on it, crazed like charcoal
                    albedo *= 1.0 - 0.50 * smoothstep(th - 0.36, th - 0.02, db);
                    albedo *= lerp(half3(1, 1, 1), half3(0.62, 0.46, 0.34), smoothstep(th - 0.09, th, db));
                    half ash = pow(saturate(s1.g * 0.75 + s2.g * 0.45 - 0.10), 2.5);
                    half3 ch = lerp(half3(0.0075, 0.0068, 0.0065), half3(0.066, 0.059, 0.054), ash);
                    ch = lerp(ch, ch * half3(1.7, 0.95, 0.60) + half3(0.012, 0.004, 0.001), smoothstep(0.55, 0.80, s2.a) * 0.7);
                    albedo = lerp(albedo, albedo * 0.03 + ch * joint, burn * 0.985);
                    half flick = 0.75 + 0.25 * sin(_StarTime * 9.0 + dn * 40.0);
                    half alive = smoothstep(0.46, 0.70, fnoise3(pd * 1.9 + 21.0 + _StarTime * 0.05));                       // the fire wanders
                    half front = smoothstep(th - 0.010, th + 0.012, db) * (1.0 - smoothstep(th + 0.022, th + 0.085, db));
                    half glow = (front * alive * (0.42 + s1.b) * (0.8 + 0.5 * _Heat) + burn * s1.b * smoothstep(0.50, 0.80, fnoise3(pd * 2.7 + 5.0)) * (0.35 + 0.6 * _Damage)) * flick;
                    // going: the plates glow from within, darker along the frames, which draw the heat off
                    if (_Heat > 0.001)
                    {
                        half F = smoothstep(0.30, 0.78, fnoise3(pd * 1.25 + 3.0 + _StarTime * 0.06) * 0.55 + s2.r * 0.30 + s1.r * 0.15);
                        float tz = (pOS.z - _ClipZ) * _DmgScale;
                        half tear = exp(-tz * tz * 0.75) * _Heat, wide = exp(-tz * tz * 0.11);                         // hottest at the break; toward her ends only here and there
                        glow += saturate(_Heat * (0.24 + 0.82 * wide) * pow(F, 3.4 - 1.6 * wide) + tear * (0.10 + 0.45 * F) - 0.05) * (1.0 - 0.66 * max(exp(-frame1 * 11.0), 0.55 * exp(-frame2 * 26.0))) * (0.72 + 0.60 * s1.g);
                        albedo *= 1.0 - 0.60 * _Heat;
                    }
                    // eaten through
                    float rt = lerp(1.12, 0.865, pow(saturate((_Damage - 0.35) / 0.6), 1.3)), rq = s1.a * 0.62 + s2.a * 0.38;
                    half rent = smoothstep(rt, rt + 0.02, rq) * burn, lip = smoothstep(rt - 0.035, rt, rq);
                    glow = max(glow, lip * lip * burn * (0.25 + 0.55 * _Heat) * flick);
                    half fire = (0.10 + smoothstep(0.25, 0.85, fnoise3(float3(su * 22.0, _StarTime * 0.7)))) * (0.45 + 0.6 * _Heat) * (1.0 - 0.35 * smoothstep(rt, rt + 0.06, rq));
                    albedo *= 1.0 - rent; glow = lerp(glow, fire, rent);
                    hotT = max(hotT, glow);
                }

                albedo = lerp(albedo, half3(0.26, 0.27, 0.29), bare * 0.85 * (1.0 - burn));
                albedo = lerp(albedo, albedo * 0.02 + half3(0.0050, 0.0042, 0.0037), min(soot * 1.06, 0.985));
                albedo = lerp(albedo, half3(0.108, 0.105, 0.104) * (0.22 + 1.55 * tone) * (1.0 - 0.60 * soot), steel);
                albedo *= 0.22 + 0.78 * saturate(sky * 1.3);
                albedo = lerp(albedo, inA, hole);
                emis = lerp(emis + StarHot(hotT), inE, hole);
                emis += half3(1.0, 0.36, 0.09) * albedo * (hurtHeat * (1.0 - hole));            // the fire in the hole lights the plating round it
                winEmis *= (1.0 - soot) * (1.0 - hole) * (1.0 - steel);
                emis += winEmis;
                slope *= (1.0 - hole) * (1.0 - 0.7 * steel); dN *= 1.0 - hole;
                bare *= (1.0 - soot) * (1.0 - burn);
                glossK = lerp(lerp(glossK, 1.5, bare) * (1.0 - soot * 0.9), (0.25 + 1.7 * tone) * (1.0 - 0.6 * soot) * sky, steel) * (1.0 - hole);
                bare = max(bare, steel * 0.45 * (1.0 - 0.7 * soot)) * (1.0 - hole);

                float3 nB = normalize(nOS - (T * slope.x + B * slope.y) * _Bump + dN);
                half3 N = normalize(TransformObjectToWorldNormal(nB));
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                float4 sc = TransformWorldToShadowCoord(i.positionWS);
                half gl = _Gloss * glossK * (1.0 - burn);
                half shn = _Shine * (0.7 + 0.6 * glossK);
                {
                    // where the surface turns a lot within one pixel its highlight spreads out and dims, instead of glittering
                    half3 nx = ddx(N), ny = ddy(N);
                    half turn = min(0.5 * (dot(nx, nx) + dot(ny, ny)), 0.35);
                    half s1 = max(2.0 / (2.0 / (shn + 2.0) + turn) - 2.0, 1.5);
                    gl *= (s1 + 2.0) / (shn + 2.0);
                    shn = s1;
                }
                StarLocalAmt = _Local; StarLift = _Lift;
                if (_StarBayA.x > 0.5) { if (_Local < 0.5) StarBaySeat(); else StarBayAt(i.positionWS); }
                if (_Local < 0.5) albedo /= 1.0 + 0.85 * albedo * albedo;            // (white cloth under a lamp keeps its folds)
                half3 diffAlb = albedo * (1.0 - 0.72 * _Metal);
                half3 col = StarLight(diffAlb, N, i.positionWS, screenUV, sc, gl, shn, _Rim);
                if (_EngCol.w > 0.001) col += (diffAlb + 0.05 * gl) * _EngCol.rgb * (StarEngines(pOS, nB) * (1.0 - StarBayW));
                half3 V = normalize(GetWorldSpaceViewDir(i.positionWS));
                half3 tint = lerp(half3(1, 1, 1), albedo * 2.2, _Metal);             // coloured metals tint what they reflect
                if (_Local < 0.5)
                {
                    half bd = saturate(dot(N, _BlastDir.xyz) * 0.6 + 0.4);
                    col += (diffAlb + 0.02 + _Metal * albedo * 0.5) * _BlastCol.rgb * (bd * _BlastDir.w);
                    col += diffAlb * _StarRoomAmb.rgb * (0.72 + 0.28 * N.y);
                    // the room's own lamps
                    for (int k = 0; k < 8; k++)
                    {
                        if (k >= (int)_StarLampN) break;
                        float3 lv = _StarLampPos[k].xyz - i.positionWS;
                        float d2 = dot(lv, lv);
                        float3 l = lv * rsqrt(max(d2, 1e-5));
                        float r2 = _StarLampPos[k].w * _StarLampPos[k].w;
                        float att = saturate(1.0 - d2 / r2); att = att * att / (1.0 + d2 * 2.2);
                        half nl = saturate(dot(N, l) * 0.72 + 0.28);
                        half sp = pow(saturate(dot(N, normalize(l + V))), shn) * gl;
                        col += _StarLampCol[k].rgb * (att * (diffAlb * nl + tint * sp * 1.6));
                    }
                }
                {
                    // a little of the sky and the planet in the paint
                    half3 R = reflect(-V, N);
                    half fres = pow(1.0 - saturate(dot(N, V)), 5.0);
                    half3 env = lerp(_StarAmbGround.rgb, _StarAmbSky.rgb, R.y * 0.5 + 0.5) * 2.4
                              + _StarFillCol.rgb * pow(saturate(dot(R, _StarFillDir.xyz) * 0.5 + 0.5), 3.0) * 3.0;
                    if (_Room > 1.5)
                    {
                        // under the canopy: open sky above the sill, a dark tub below it
                        float3 Rc = normalize(TransformWorldToObjectDir(R));
                        half3 skyC = _StarAmbSky.rgb * 4.0 + _StarFillCol.rgb * 1.4 + _StarSunCol.rgb * (0.05 + 1.6 * pow(saturate(dot(R, _StarSunDir.xyz)), 28.0));
                        env = lerp(_StarAmbGround.rgb * 0.8, skyC, smoothstep(-0.12, 0.10, Rc.y));
                    }
                    else if (_Room > 0.5)
                    {
                        // inside the bridge: a dark room with a band of bright windows ahead, broken by their posts
                        float3 Ro = normalize(TransformWorldToObjectDir(R));
                        half band = smoothstep(-0.44, -0.33, Ro.y) * (1.0 - smoothstep(0.24, 0.33, Ro.y)) * smoothstep(-0.62, -0.30, Ro.z);
                        half az = atan2(Ro.x, Ro.z) * 1.41;                           // one post every 41 degrees
                        half posts = smoothstep(0.05, 0.10, abs(frac(az + 0.5) - 0.5) * -1.0 + 0.5);
                        half3 sky = _StarAmbSky.rgb * 5.0 + _StarFillCol.rgb * 1.6 + _StarSunCol.rgb * (0.10 + 1.4 * pow(saturate(dot(R, _StarSunDir.xyz)), 24.0));
                        env = lerp(_StarAmbGround.rgb * 0.9, sky, band * posts);
                    }
                    if (StarBayW > 0.001)
                    {
                        half rough = sqrt(2.0 / (shn + 2.0));
                        half3 hall = StarBayMirror(mul((float3x3)_StarBayM, R), rough, clamp(dot(N, V), 0.05, 1.0));
                        if (_Room > 1.5) hall *= smoothstep(-0.12, 0.10, normalize(TransformWorldToObjectDir(R)).y);      // (the tub hides what is below its sill)
                        env = lerp(env, hall * _Hall, StarBayW);
                    }
                    half F = lerp((_Local < 0.5 ? 0.03 : 0.055 + 0.05 * saturate(glossK - 0.6)) + 0.30 * bare + 0.62 * _Metal, 1.0, fres * (0.55 - 0.05 * _Metal));
                    col += env * tint * F * saturate(gl * 1.6);
                }
                if (_Glass > 0.5)
                {
                    half fr = pow(1.0 - saturate(dot(N, V)), 2.5);
                    col += (_StarAmbSky.rgb * 3.0 + _StarRimCol.rgb) * fr * 0.8;
                }
                half em = saturate((e - 0.3) / 0.6);
                col = lerp(col, albedo * _Emission, em * (1.0 - hole));
                col += emis;
                if (StarBayW > 0.001 && _Local > 0.5) col = StarBayAir(col, distance(_WorldSpaceCameraPos, i.positionWS));
                col = lerp(col, _FlashColor.rgb * 3.0, _Flash) + eaten;
                return half4(clamp(col, 0.0, 900.0), i.cover);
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
            #pragma multi_compile_local _ STAR_SPLIT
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
                o.positionCS = StarStand(cs, v.positionOS.xyz);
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
            #pragma multi_compile_local _ STAR_SPLIT
            struct V2 { float4 positionCS : SV_POSITION; float3 positionOS : TEXCOORD0; };
            V2 vert(Attributes v)
            {
                V2 o;
                UNITY_SETUP_INSTANCE_ID(v);
                half cover;
                o.positionCS = StarStand(TransformWorldToHClip(StarWire(TransformObjectToWorld(v.positionOS.xyz), TransformObjectToWorldNormal(v.normalOS), v.color.a, cover)), v.positionOS.xyz);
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
            #pragma multi_compile_local _ STAR_SPLIT
            struct V2 { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; float3 positionOS : TEXCOORD1; };
            V2 vert(Attributes v)
            {
                V2 o;
                UNITY_SETUP_INSTANCE_ID(v);
                half cover;
                o.positionCS = StarStand(TransformWorldToHClip(StarWire(TransformObjectToWorld(v.positionOS.xyz), TransformObjectToWorldNormal(v.normalOS), v.color.a, cover)), v.positionOS.xyz);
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

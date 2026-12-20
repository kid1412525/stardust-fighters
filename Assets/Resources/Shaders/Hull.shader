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
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    HLSLINCLUDE
    #include "StarCommon.hlsl"

    CBUFFER_START(UnityPerMaterial)
        half4 _Color, _WinColor, _FlashColor;
        float4 _WinSize;
        float _PanelScale, _PanelAmt, _WinGlow, _Emission, _Gloss, _Shine, _Rim, _Damage, _Heat, _DmgScale, _Flash, _ClipZ, _ClipSign, _Glass, _Cull;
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
                float2 uv = topFace ? pOS.xz : (an.x > an.z ? pOS.zy : pOS.xy);

                // ── plating ──
                half3 emis = 0;
                if (_PanelAmt > 0.001)
                {
                    float2 p1 = uv / _PanelScale;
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
                    float e1 = min(min(f1.x, 1.0 - f1.x), min(f1.y, 1.0 - f1.y));
                    float e2 = min(min(f2.x, 1.0 - f2.x), min(f2.y, 1.0 - f2.y));
                    float line1 = 1.0 - smoothstep(0.012, 0.012 + aa1 * 1.5, e1);
                    float line2 = 1.0 - smoothstep(0.02, 0.02 + aa2 * 1.5, e2);
                    float tone = 1.0 + ((h1 - 0.5) * 0.16 * vis1 + (h2 - 0.5) * 0.09 * vis2) * _PanelAmt;
                    tone *= 1.0 - (line1 * 0.42 * vis1 + line2 * 0.22 * vis2) * _PanelAmt;
                    // a few service hatches / darker inset panels
                    tone *= 1.0 - step(0.93, h2) * 0.25 * vis2 * _PanelAmt;
                    albedo *= tone;
                }

                // ── lit windows on marked walls ──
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
                    emis += _WinColor.rgb * amount * _WinGlow * (0.6 + 0.8 * fhash(wc + 9.3));
                    albedo *= 1.0 - box * (1.0 - lit) * 0.5 * sharp;
                }

                // ── battle damage ──
                half burn = 0;
                if (_Damage > 0.001 || _Heat > 0.001)
                {
                    float dn = fnoise3(pOS * _DmgScale) * 0.62 + fnoise3(pOS * _DmgScale * 3.3 + 4.1) * 0.38;
                    float th = 1.0 - _Damage * 0.78;
                    burn = smoothstep(th, th + 0.10, dn);
                    albedo *= lerp(1.0, 0.16, burn);
                    float rimb = burn * (1.0 - burn) * 4.0;
                    float flick = 0.7 + 0.3 * sin(_StarTime * 9.0 + dn * 40.0);
                    emis += hot * rimb * (1.2 + 3.0 * _Heat) * flick;
                    float cr = fnoise3(pOS * _DmgScale * 2.1 + 13.0);
                    float crack = 1.0 - smoothstep(0.0, 0.035, abs(cr - 0.5));
                    emis += hot * crack * (burn * 1.5 + _Heat * 5.0) * flick;
                    emis += hot * _Heat * _Heat * 0.6;
                }

                half3 N = normalize(i.normalWS);
                float2 screenUV = GetNormalizedScreenSpaceUV(i.positionCS);
                float4 sc = TransformWorldToShadowCoord(i.positionWS);
                half3 col = StarLight(albedo, N, i.positionWS, screenUV, sc, _Gloss * (1.0 - burn), _Shine, _Rim);
                if (_Glass > 0.5)
                {
                    half3 V = normalize(GetWorldSpaceViewDir(i.positionWS));
                    half fr = pow(1.0 - saturate(dot(N, V)), 2.5);
                    col += (_StarAmbSky.rgb * 3.0 + _StarRimCol.rgb) * fr * 0.8;
                }
                half em = saturate((e - 0.3) / 0.6);
                col = lerp(col, albedo * _Emission, em);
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

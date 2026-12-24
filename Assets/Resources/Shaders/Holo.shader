// Miniatures of light over the bridge's plotting table: real ship meshes drawn as thin glowing models.
// First pass fills depth only, so a model never shows its own inside; the second lights its outline and draws scan lines.
Shader "Star/Holo"
{
    Properties
    {
        _Color ("Colour", Color) = (0.3, 0.75, 1, 1)
        _Intensity ("Intensity", Float) = 1
        _Fade ("Fade", Range(0,1)) = 1
        _Lines ("Scan lines per metre", Float) = 260
        _Solid ("Plain light (markers, lines)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        HLSLINCLUDE
        #include "StarCommon.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Intensity, _Fade, _Lines, _Solid;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
        ENDHLSL
        Pass
        {
            Name "Depth"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite On ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            float4 vert(Attributes v) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(v); return TransformObjectToHClip(v.positionOS.xyz); }
            half4 frag() : SV_Target { clip(0.5 - _Solid); return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "Light"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off ZTest LEqual
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct V2 { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; float3 positionWS : TEXCOORD1; };
            V2 vert(Attributes v)
            {
                V2 o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            half4 frag(V2 i) : SV_Target
            {
                half3 c = _Color.rgb * _Intensity;
                if (_Solid > 0.5) return half4(c * _Fade * _Color.a, 0);
                half3 N = normalize(i.normalWS), V = normalize(GetWorldSpaceViewDir(i.positionWS));
                half nv = saturate(dot(N, V));
                half rim = pow(1.0 - nv, 2.2);
                half key = saturate(dot(N, normalize(half3(0.3, 0.9, -0.3))) * 0.6 + 0.4);
                float ln = frac(i.positionWS.y * _Lines - _StarTime * 1.3);
                float vis = saturate(1.6 - fwidth(i.positionWS.y * _Lines) * 2.0);
                half scan = lerp(0.85, 0.62 + 0.38 * smoothstep(0.25, 0.5, ln) * (1.0 - smoothstep(0.80, 1.0, ln)) * 1.6, vis);
                half flick = 0.96 + 0.04 * sin(_StarTime * 47.0);
                half3 col = c * (0.16 + 0.42 * key + 1.5 * rim) * scan * flick;
                return half4(col * _Fade, 0.72 * _Fade);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

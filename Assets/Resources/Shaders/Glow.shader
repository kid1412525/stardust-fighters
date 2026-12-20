// Unlit HDR colour: glowing model parts (vertex colours), engine flames, shield shells.
Shader "Star/Glow"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 0.8, 0.4, 1)
        _Core ("Core colour", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Float) = 3
        _Power ("Power (per object)", Float) = 1
        _Shape ("Shape", Float) = 0     // 0 mesh (vertex colour), 1 engine flame cone (uv.y along), 2 fresnel shell
        [Enum(UnityEngine.Rendering.BlendMode)] _Src ("Src", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _Dst ("Dst", Float) = 0
        [Enum(Off,0,On,1)] _ZWrite ("ZWrite", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "Glow"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_Src] [_Dst]
            ZWrite [_ZWrite] Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "StarCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color, _Core;
                float _Intensity, _Power, _Shape, _Src, _Dst, _ZWrite, _Cull;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; half3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; float3 positionOS : TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.color = v.color;
                o.uv = v.uv;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionOS = v.positionOS.xyz;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                int shape = (int)(_Shape + 0.5);
                half3 V = normalize(GetWorldSpaceViewDir(i.positionWS));
                half3 N = normalize(i.normalWS);
                if (shape == 0)
                {
                    half3 vc = pow(abs(i.color.rgb), 2.2);
                    return half4(vc * _Color.rgb * (_Intensity * _Power), 1);
                }
                if (shape == 1)
                {
                    // flame: uv.y 0 at the nozzle → 1 at the tip; brighter where we look through more of the cone
                    float t = i.uv.y;
                    float fl = fnoise(float2(i.uv.x * 9.0, t * 5.0 - _StarTime * 14.0));
                    float body = pow(saturate(1.0 - t), 1.6) * (0.75 + 0.5 * fl);
                    float thick = 0.35 + 0.65 * abs(dot(N, V));
                    half3 c = lerp(_Color.rgb, _Core.rgb, saturate(body * 1.3 - 0.35)) * body * thick * (_Intensity * _Power);
                    return half4(c, 0);
                }
                {
                    half fr = pow(1.0 - saturate(abs(dot(N, V))), 2.0);
                    return half4(_Color.rgb * fr * (_Intensity * _Power), 0);
                }
            }
            ENDHLSL
        }
    }
    FallBack Off
}

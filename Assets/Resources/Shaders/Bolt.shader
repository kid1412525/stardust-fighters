// Energy bolts, drawn instanced. The instance matrix carries: translation = tail position, Z axis = direction × length,
// X axis length = width. The quad is turned to face the camera around the bolt's axis.
Shader "Star/Bolt"
{
    Properties
    {
        _Color ("Colour", Color) = (0.3, 0.7, 1, 1)
        _Core ("Core colour", Color) = (1, 1, 1, 1)
        _Intensity ("Intensity", Float) = 6
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "Bolt"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "StarCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color, _Core;
                float _Intensity;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float fade : TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 origin = TransformObjectToWorld(float3(0, 0, 0));
                float3 axis = TransformObjectToWorld(float3(0, 0, 1)) - origin;
                float width = length(TransformObjectToWorld(float3(1, 0, 0)) - origin);
                float3 p = origin + axis * v.positionOS.z;
                float3 toCam = _WorldSpaceCameraPos - p;
                float dist = length(toCam);
                float3 an = normalize(axis);
                float3 side = cross(an, toCam / max(dist, 1e-4));
                float sl = length(side);
                side = sl > 1e-4 ? side / sl : float3(1, 0, 0);
                // keep distant bolts at least ~1.5 px wide so the battle reads from afar
                float minW = dist * 0.0016;
                float w = max(width, minW);
                p += side * (v.positionOS.x * w);
                // looking down the barrel: fatten along the view so it does not vanish
                o.positionCS = TransformWorldToHClip(p);
                o.uv = v.uv;
                o.fade = saturate(width / max(w, 1e-4)) * 0.6 + 0.4;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float x = abs(i.uv.x * 2.0 - 1.0);
                float y = i.uv.y;
                float ends = smoothstep(0.0, 0.10, y) * smoothstep(0.0, 0.22, 1.0 - y);
                float taper = lerp(0.55, 1.0, y);                    // slimmer tail
                float xx = x / taper;
                float glow = exp(-xx * xx * 5.0) * ends;
                float core = exp(-xx * xx * 40.0) * ends;
                half3 c = (_Color.rgb * glow + _Core.rgb * core * 1.4) * _Intensity * i.fade;
                return half4(c, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

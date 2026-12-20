// Capital-ship shield shell: invisible until struck. Up to 8 recent hits ripple across the hexagonal lattice.
Shader "Star/Shield"
{
    Properties
    {
        _Color ("Colour", Color) = (0.3, 0.7, 1, 1)
        _Intensity ("Intensity", Float) = 3
        _Idle ("Idle glow", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+5" }
        Pass
        {
            Name "Shield"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "StarCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity, _Idle;
            CBUFFER_END
            float4 _Hits[8];            // xyz = unit direction in object space, w = age (seconds; < 0 = unused)
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dirOS : TEXCOORD0; half3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.dirOS = v.positionOS.xyz;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dirOS);
                float amount = 0.0;
                for (int k = 0; k < 8; k++)
                {
                    float age = _Hits[k].w;
                    if (age < 0.0 || age > 1.6) continue;
                    float ang = acos(clamp(dot(d, _Hits[k].xyz), -1.0, 1.0));
                    float life = 1.0 - age / 1.6;
                    float blob = exp(-ang * ang * 14.0) * life * life;
                    float wave = exp(-pow((ang - age * 1.1) / 0.09, 2.0)) * life;
                    amount += blob * 1.6 + wave * 0.9;
                }
                half3 V = normalize(GetWorldSpaceViewDir(i.positionWS));
                half fr = pow(1.0 - saturate(dot(normalize(i.normalWS), V)), 2.5);
                amount += _Idle * (0.15 + fr);
                if (amount < 0.002) discard;
                // hex lattice from two spherical coordinates
                float2 uv = float2(atan2(d.x, d.z) * 3.0, asin(clamp(d.y, -1.0, 1.0)) * 6.0) * 4.0;
                float2 a2 = float2(uv.x * 1.1547, uv.y + uv.x * 0.57735);
                float2 f = frac(a2) - 0.5;
                float cell = max(abs(f.x), abs(f.y));
                float lines = smoothstep(0.40, 0.5, cell);
                half3 c = _Color.rgb * amount * (0.35 + lines * 1.3 + fr * 0.8) * _Intensity;
                return half4(c, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

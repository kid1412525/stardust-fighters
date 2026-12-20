// Engine and missile trails (TrailRenderer): uv.x along the trail (0 head → 1 tail), uv.y across.
Shader "Star/Trail"
{
    Properties
    {
        _Color ("Colour", Color) = (0.3, 0.7, 1, 1)
        _Intensity ("Intensity", Float) = 3
        _Smoke ("Smoke (0 glow, 1 smoke)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "Trail"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "StarCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity, _Smoke;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float x = abs(i.uv.y * 2.0 - 1.0);
                float along = 1.0 - i.uv.x;
                float body = exp(-x * x * 4.5);
                half3 tint = _Color.rgb * i.color.rgb;
                if (_Smoke > 0.5)
                {
                    float n = fnoise(float2(i.uv.x * 26.0, i.uv.y * 3.0));
                    float a = body * along * (0.45 + 0.55 * n) * i.color.a * _Color.a;
                    half3 c = half3(0.5, 0.5, 0.52) * (_StarAmbSky.rgb * 2.0 + _StarSunCol.rgb * 0.3 + 0.04) + tint * _Intensity * pow(along, 6.0);
                    return half4(c * a, a);
                }
                float core = exp(-x * x * 30.0);
                half3 c = (tint * body + half3(1, 1, 1) * core * along) * along * along * _Intensity * i.color.a;
                return half4(c, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

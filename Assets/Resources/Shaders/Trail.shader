// Engine and missile trails (TrailRenderer): uv.x along the trail (0 head → 1 tail), uv.y across.
Shader "Star/Trail"
{
    Properties
    {
        _Color ("Colour", Color) = (0.3, 0.7, 1, 1)
        _Intensity ("Intensity", Float) = 3
        _Smoke ("Smoke (0 glow, 1 smoke)", Float) = 0
        _Near ("Fades in between these distances (m)", Vector) = (2.5, 13, 0, 0)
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
                float4 _Near;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.ws);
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
                    // lumps fixed in space, finer ones as one comes nearer; it thins out where the camera flies through it
                    float px = length(fwidth(i.ws));
                    float n = fnoise(i.ws.xy * 0.15 + i.ws.z * 0.11), n2 = fnoise(i.ws.yz * 0.62 + i.ws.x * 0.47), n3 = fnoise(i.ws.xz * 2.1 + i.ws.y * 1.7);
                    // seen almost end-on the lumps are squeezed together like the teeth of a comb (cells = how many fit into the width of the trail): there it is smooth
                    float cells = max(length(ddx(i.ws)), length(ddy(i.ws))) / max(fwidth(i.uv.y), 1e-5);
                    n = lerp(0.5, n, saturate(2.2 - cells * 0.15)); n2 = lerp(0.5, n2, saturate(1.9 - cells * 0.16)); n3 = lerp(0.5, n3, saturate(1.7 - cells * 0.17));
                    float dens = body * (0.26 + 0.78 * n + saturate(1.0 - px * 0.5) * 0.55 * (n2 - 0.5) + saturate(1.0 - px * 1.6) * 0.40 * (n3 - 0.5));
                    float er = 0.08 + i.uv.x * 0.42;
                    float dc = length(_WorldSpaceCameraPos - i.ws);
                    float a = smoothstep(er, er + 0.36, dens) * along * i.color.a * _Color.a * saturate((dc - 4.0) / 26.0);
                    half3 c = half3(0.5, 0.5, 0.52) * (_StarAmbSky.rgb * 2.0 + _StarSunCol.rgb * 0.3 + 0.04) + tint * _Intensity * pow(along, 6.0);
                    return half4(c * a, a);
                }
                float s0 = max(0.183, fwidth(i.uv.y * 2.0) * 0.75);                 // (the white core never gets finer than a pixel)
                float core = exp(-x * x / (s0 * s0)) * (0.183 / s0);
                half3 c = (tint * body + half3(1, 1, 1) * core * along) * along * along * _Intensity * i.color.a;
                return half4(c * smoothstep(_Near.x, _Near.y, length(_WorldSpaceCameraPos - i.ws)), 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

// Clear canopies of the small craft: what the glass mirrors, laid over what is seen through it. One layer, premultiplied, no depth of its own.
Shader "Star/Glass"
{
    Properties
    {
        _Tint ("Colour of the haze in the glass", Color) = (0.62, 0.80, 0.88, 1)
        _Dense ("How much it holds back", Range(0, 1)) = 0.14
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" }
        Pass
        {
            Name "Glass"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "StarCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _Dense;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; float3 os : TEXCOORD2; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.ws);
                o.n = TransformObjectToWorldNormal(v.normalOS);
                o.os = v.positionOS.xyz;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half3 N = normalize(i.n), V = normalize(_WorldSpaceCameraPos - i.ws), R = reflect(-V, N);
                half nv = saturate(dot(N, V));
                half F = 0.045 + 0.955 * pow(1.0 - nv, 5.0);
                // the sky, the planet, the sun
                half3 env = lerp(_StarAmbGround.rgb, _StarAmbSky.rgb, smoothstep(-0.35, 0.65, R.y)) * 3.4 + _StarFillCol.rgb * pow(saturate(dot(R, _StarFillDir.xyz) * 0.5 + 0.5), 4.0) * 3.2;
                half s = saturate(dot(R, _StarSunDir.xyz));
                half3 sun = _StarSunCol.rgb * (pow(s, 1400.0) * 90.0 + pow(s, 90.0) * 1.3);
                half3 lit = (_StarAmbSky.rgb + _StarAmbGround.rgb) * 0.8 + _StarFillCol.rgb * 0.5 + _StarSunCol.rgb * saturate(dot(N, _StarSunDir.xyz) * 0.6 + 0.4) * 0.35;
                if (_StarBayA.x > 0.5)
                {
                    StarBayAt(i.ws);
                    if (StarBayW > 0.001)
                    {
                        half3 hall = StarBayMirror(mul((float3x3)_StarBayM, R), 0.035, max(nv, 0.05));
                        env = lerp(env, hall, StarBayW); sun *= 1.0 - StarBayW;
                        lit = lerp(lit, BayCool * (0.30 * _StarBayA.y), StarBayW);
                    }
                }
                // breath, dust and fine scratches: they show where one looks along the glass
                half dust = fnoise(i.os.xz * 5.0 + i.os.y * 3.0) * 0.6 + fnoise(i.os.zy * 17.0) * 0.4;
                half haze = (0.018 + 0.16 * pow(1.0 - nv, 2.2)) * (0.55 + 0.9 * dust);
                half3 c = env * F + sun * (F + 0.05) + _Tint.rgb * lit * haze;
                half a = saturate(_Dense + haze * 0.6 + F * (1.0 - _Dense));
                c *= exp(-distance(_WorldSpaceCameraPos, i.ws) * _StarBayB.w * StarBayW);
                return half4(clamp(c, 0.0, 900.0), a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

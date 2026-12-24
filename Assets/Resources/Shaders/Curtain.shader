// The curtain of force that keeps the air in the launch hall: a film across the mouth, all but invisible until something goes through it.
// Quad in the plane of the mouth; uv = metres from its middle.
Shader "Star/Curtain"
{
    Properties
    {
        _Color ("Colour", Color) = (0.30, 0.74, 1, 1)
        _Intensity ("Intensity", Float) = 1
        _Pierce ("Pierced at (xy, m), seconds ago (z, < 0 = not yet)", Vector) = (0, 0, -1, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+4" }
        Pass
        {
            Name "Curtain"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "StarCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity;
                float4 _Pierce;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.uv;
                // distance to the rounded edge of the opening (metres, positive inside)
                float2 d = abs(p - float2(0.0, 0.35)) - float2(12.3, 2.75);
                float rim = min(-(length(max(d, 0.0)) + min(max(d.x, d.y), 0.0) - 2.2), p.y + 2.4);
                clip(rim);
                // slow veils drifting upward, a honeycomb that shows only where the veil is thick
                float veil = fnoise(float2(p.x * 0.22 + 3.0, p.y * 0.5 - _StarTime * 0.35)) * 0.6 + fnoise(float2(p.x * 0.9 - _StarTime * 0.15, p.y * 1.7 - _StarTime * 0.8)) * 0.4;
                float2 px = fwidth(p);
                float2 h = StarHex(p / 0.62);
                float lines = StarHexLine(h, 0.04, max(px.x, px.y) / 0.62);
                float a = 0.030 + 0.050 * veil * veil + lines * 0.030 * veil + 0.34 * exp(-rim * 2.6) + 0.10 * exp(-rim * 0.55);
                // a machine has gone through: a ring runs outward from the hole it made
                float age = _Pierce.z;
                if (age >= 0.0 && age < 1.2)
                {
                    float r = length((p - _Pierce.xy) * float2(1.0, 1.25)), front = age * 26.0 + 1.0, life = 1.0 - age / 1.2;
                    float x = (r - front) / (0.7 + age * 2.2);
                    a += exp(-x * x) * life * (0.55 + 1.5 * lines) + exp(-r * r * 0.05) * life * life * (0.35 + 0.8 * h.y * lines);
                    a *= lerp(1.0, smoothstep(front * 0.35, front, r) * 0.9 + 0.1, life);           // it takes a moment to close again
                }
                return half4(_Color.rgb * a * _Intensity, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

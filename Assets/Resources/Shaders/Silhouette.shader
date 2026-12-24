// The outline of the ship under the sight (Silhouette.cs). Pass 0 fills her shape with white, pass 1 turns the shape into a line round it:
// white where the line is bright, black where its dark seam lies, alpha = how much there is of either. The interface gives it its colour.
// Both passes are drawn by hand, outside the render pipeline.
Shader "Star/Silhouette"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off
        Pass
        {
            Name "Shape"
            Tags { "LightMode" = "StarShape" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4x4 _ToClip;
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings vert(Attributes v) { Varyings o; o.positionCS = mul(_ToClip, float4(v.positionOS.xyz, 1.0)); return o; }
            half4 frag(Varyings i) : SV_Target { return half4(1, 1, 1, 1); }
            ENDHLSL
        }
        Pass
        {
            Name "Line"
            Tags { "LightMode" = "StarLine" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_Shape); SAMPLER(sampler_Shape);
            float4 _Unit;               // xy: one unit of the interface's panel in this picture; z: width of the bright line, w: of the seam outside it (units)
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = float4(v.positionOS.xy * 2.0 - 1.0, 0.5, 1.0);
                o.uv = float2(v.positionOS.x, 1.0 - v.positionOS.y);        // clip-space top is the first texel row (Metal, Direct3D)
                return o;
            }
            float At(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_Shape, sampler_Shape, uv, 0).r; }
            half4 frag(Varyings i) : SV_Target
            {
                float self = At(i.uv), line_ = 0.0, wide = 0.0;
                [unroll] for (int k = 0; k < 16; k++)
                {
                    float2 d; sincos(k * 0.392699, d.y, d.x); d *= _Unit.xy;
                    line_ = max(line_, max(At(i.uv + d * _Unit.z), At(i.uv + d * (_Unit.z * 0.5))));
                    wide = max(wide, At(i.uv + d * (_Unit.z + _Unit.w)));
                }
                line_ *= 1.0 - self;
                float seam = max(wide, line_) * (1.0 - self) * (1.0 - line_) * 0.62;
                float a = line_ + seam;
                float w = line_ / max(a, 1e-3);
                return half4(w, w, w, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

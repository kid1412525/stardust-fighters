// CPU particles (Fx.cs): one quad per particle, expanded here. Premultiplied blending, so glow and smoke share one draw.
// vertex: position = centre, normal = stretch axis × length (zero → camera facing)
// uv0 = (corner x, corner y, shape, intensity), uv1 = (size, rotation, age01, seed), colour = tint (rgb sRGB, a = opacity)
// shapes: 0 soft glow · 1 flare (hot core + halo) · 2 smoke · 3 shock ring · 4 spark/streak · 5 fireball (colour ramps with age) · 6 hex shield flash
Shader "Star/Particle"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" }
        Pass
        {
            Name "Particle"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "StarCommon.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; float4 uv0 : TEXCOORD0; float4 uv1 : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float4 uv0 : TEXCOORD0; float4 uv1 : TEXCOORD1; float3 positionWS : TEXCOORD2; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 c = v.positionOS.xyz;                      // world space already (mesh sits at the origin)
                float2 corner = v.uv0.xy;
                float size = v.uv1.x;
                float3 right = UNITY_MATRIX_I_V._m00_m10_m20;
                float3 up = UNITY_MATRIX_I_V._m01_m11_m21;
                float al = length(v.normalOS);
                float3 p;
                if (al > 1e-4)
                {
                    float3 an = v.normalOS / al;
                    float3 toCam = normalize(_WorldSpaceCameraPos - c);
                    float3 side = cross(an, toCam);
                    float sl = length(side);
                    side = sl > 1e-4 ? side / sl : right;
                    float dist = length(_WorldSpaceCameraPos - c);
                    float w = max(size, dist * 0.0011);
                    p = c + an * (corner.y * al * 0.5) + side * (corner.x * w);
                }
                else
                {
                    float sn, cs;
                    sincos(v.uv1.y, sn, cs);
                    float2 r = float2(corner.x * cs - corner.y * sn, corner.x * sn + corner.y * cs);
                    p = c + (right * r.x + up * r.y) * size;
                }
                o.positionWS = p;
                o.positionCS = TransformWorldToHClip(p);
                o.color = v.color;
                o.uv0 = v.uv0;
                o.uv1 = v.uv1;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float2 q = i.uv0.xy;
                float r = length(q);
                int shape = (int)(i.uv0.z + 0.5);
                float inten = i.uv0.w;
                float age = i.uv1.z;
                float seed = i.uv1.w;
                half3 tint = pow(abs(i.color.rgb), 2.2);
                half op = i.color.a;
                if (shape == 0)
                {
                    float g = saturate(1.0 - r);
                    g = g * g;
                    return half4(tint * g * inten * op, 0);
                }
                if (shape == 1)
                {
                    float g = saturate(1.0 - r);
                    float halo = g * g * g;
                    float core = exp(-r * r * 28.0);
                    float rays = exp(-abs(q.y) * 34.0) * exp(-abs(q.x) * 2.6) * 0.6 + exp(-abs(q.x) * 34.0) * exp(-abs(q.y) * 4.5) * 0.25;
                    half3 c = tint * (halo * 0.8 + rays) + half3(1, 1, 1) * core * 1.6;
                    return half4(c * inten * op, 0);
                }
                if (shape == 2)
                {
                    float n = ffbm(q * 1.7 + seed * 17.0 + float2(0, age * 0.6));
                    float body = saturate(1.0 - r);
                    float a = smoothstep(0.18 + age * 0.35, 0.75, body * (0.55 + n * 0.9));
                    a *= op * (1.0 - age) * (1.0 - age * 0.3);
                    half shade = 0.55 + 0.45 * saturate(q.y * 0.6 + n * 0.6);      // fake top light
                    half3 c = tint * shade * (_StarAmbSky.rgb * 2.2 + _StarSunCol.rgb * 0.35 + 0.05);
                    c += half3(1.0, 0.45, 0.12) * inten * pow(saturate(1.0 - age * 2.2), 2.0) * n;     // still glowing when young
                    return half4(c * a, a);
                }
                if (shape == 3)
                {
                    float w = 0.06 + age * 0.05;
                    float ring = exp(-pow((r - 0.86) / w, 2.0));
                    float inner = saturate(1.0 - r / 0.86) * 0.12;
                    return half4(tint * (ring + inner) * inten * op * (1.0 - age), 0);
                }
                if (shape == 4)
                {
                    float x = abs(q.x);
                    float y = q.y * 0.5 + 0.5;
                    float body = exp(-x * x * 9.0) * smoothstep(0.0, 0.15, y) * smoothstep(0.0, 0.5, 1.0 - y);
                    half3 c = tint * body + half3(1, 1, 1) * exp(-x * x * 60.0) * smoothstep(0.3, 1.0, y) * 0.8;
                    return half4(c * inten * op, 0);
                }
                if (shape == 5)
                {
                    float n = ffbm(q * 2.1 + seed * 23.0 + float2(age * 0.9, -age * 0.5));
                    float body = saturate(1.0 - r);
                    float d = body * (0.5 + n * 1.05);
                    float edge = 0.20 + age * 0.55;
                    float a = smoothstep(edge, edge + 0.22, d);
                    float heat = saturate(d * 1.5 - age * 1.25 + 0.25);
                    half3 fire = lerp(half3(0.9, 0.12, 0.02), half3(1.0, 0.55, 0.12), smoothstep(0.15, 0.5, heat));
                    fire = lerp(fire, half3(1.0, 0.92, 0.7), smoothstep(0.5, 0.9, heat));
                    float glowAmt = saturate(1.15 - age * 1.5);
                    half3 emit = fire * tint * (1.0 + 5.0 * heat) * inten * glowAmt;
                    float sa = a * saturate((age - 0.25) * 1.8) * (1.0 - smoothstep(0.75, 1.0, age)) * 0.85;     // turns into smoke
                    half3 smoke = half3(0.05, 0.045, 0.045) * (0.6 + n);
                    return half4(emit * a * op + smoke * sa * op, sa * op);
                }
                {
                    // hex shield flash
                    float2 h = q * 5.0;
                    float2 a2 = float2(h.x * 1.1547, h.y + h.x * 0.57735);
                    float2 f = frac(a2) - 0.5;
                    float cell = max(abs(f.x), abs(f.y));
                    float lines = smoothstep(0.38, 0.5, cell);
                    float g = saturate(1.0 - r);
                    float wave = exp(-pow((r - age * 1.1) / 0.16, 2.0));
                    half3 c = tint * (g * g * 0.5 + lines * g * 1.2 + wave * 0.9) + half3(1, 1, 1) * exp(-r * r * 30.0) * (1.0 - age);
                    return half4(c * inten * op * (1.0 - age), 0);
                }
            }
            ENDHLSL
        }
    }
    FallBack Off
}

// The mouth of a launch hall seen from outside: a pane let into the hull that shows the room behind it, worked out for every pixel (no geometry inside).
// The walls carry a picture of the real hall (LaunchBay.cs; taken by its Shoot()), so that nothing changes when the camera passes through.
// Pane space, metres of the ship: x along the hull, y up, z out of the ship; the pane is z = 0. Hall space as in StarBay.hlsl.
Shader "Star/Mouth"
{
    Properties
    {
        _HallMap ("The hall, from its mouth", 2D) = "black" {}
        _Size ("Mouth width, height, armour", Vector) = (27, 9, 2, 0)
        _Trim ("Trim", Color) = (0.3, 0.8, 1, 1)
        _Unit ("Metres of the hall per metre of the ship", Float) = 1
        _Power ("Lamps", Float) = 1
        _Glow ("Launch", Float) = 0
        _Fire ("Burning inside", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "Mouth"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "StarCommon.hlsl"
            TEXTURE2D(_HallMap); SAMPLER(sampler_HallMap);
            CBUFFER_START(UnityPerMaterial)
                float4x4 _ToHall; float4 _Size; half4 _Trim; float _Unit, _Power, _Glow, _Fire;
            CBUFFER_END
            struct Varyings { float4 positionCS : SV_POSITION; float3 p : TEXCOORD0; float3 v : TEXCOORD1; };
            Varyings vert(float4 positionOS : POSITION)
            {
                Varyings o;
                float3 w = TransformObjectToWorld(positionOS.xyz);
                o.positionCS = TransformWorldToHClip(w);
                o.p = positionOS.xyz;
                o.v = TransformWorldToObjectDir(w - _WorldSpaceCameraPos, false);
                return o;
            }

            // the picture: taken from Eye, the middle spread wide and the sides drawn together (same numbers as LaunchBay.Shoot); foot: metres one pixel covers at h
            static const float3 Eye = float3(0.0, 2.3, 3.0);
            half3 Hall(float3 h, float foot)
            {
                float3 v = h - Eye; float iz = 1.0 / max(-v.z, 0.05);
                float2 q = float2(0.25, 0.35), t = clamp(v.xy * iz / float2(4.8, 1.6), -0.995, 0.995), a = abs(t) + q;
                float2 texels = 0.5 * (1.0 + q) * q / (a * a) / float2(4.8, 1.6) * float2(2048.0, 1024.0) * iz;
                half3 c = SAMPLE_TEXTURE2D_LOD(_HallMap, sampler_HallMap, 0.5 + 0.5 * t * (1.0 + q) / a, log2(max(foot * max(texels.x, texels.y), 1.0))).rgb;
                return c / max(1.0 - c, 0.02);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.p, d = normalize(i.v);
                float cam = length(i.v), px = max(length(fwidth(d)), 1e-4);                  // metres to the eye; what one pixel covers, per metre of distance
                float2 half_ = _Size.xy * 0.5; float wall = _Size.z;
                d.z = min(d.z, -1e-3);
                float ndv = -d.z;
                half3 col;

                // the armour the mouth is cut through
                float ta = wall / -d.z; float2 q = p.xy + d.xy * ta, over = abs(q) - half_;
                float3 o = mul(_ToHall, float4(p + d * ta, 1.0)).xyz;
                const float Deck = -2.4, Top = 6.3, Side = 27.0, End = 112.0;
                bool frame = max(over.x, over.y) > 0.0, sill = !frame && o.y < Deck;
                if (frame || sill)
                {
                    float t = ta, along = o.x, z = 1.0; bool sideFace = false;
                    if (frame)
                    {
                        float2 sg = float2(d.x < 0.0 ? -1.0 : 1.0, d.y < 0.0 ? -1.0 : 1.0), te = max((half_ - p.xy * sg) / max(abs(d.xy), 1e-4), 0.0);
                        t = min(te.x, te.y); sideFace = te.x < te.y;
                        float3 h = p + d * t;
                        along = sideFace ? h.y : h.x; z = -h.z / wall;
                    }
                    float foot = px * (cam + t);
                    half lit = lerp(0.20, 0.75, z);                                         // it takes the light of the room at its inner edge
                    if (frame && !sideFace && d.y > 0.0) lit *= 0.45;
                    half3 paint = half3(0.52, 0.55, 0.58);
                    // black and yellow: round the outer edge, and along the edge of the deck
                    float band = frame ? 0.42 - z : o.y - (Deck - 0.55), skew = frame ? along - wall * z : along + o.y;
                    float haz = smoothstep(0.42, 0.42 + 0.08, abs(frac(skew * 0.42 * _Unit) - 0.5) * 2.0);
                    if (sill) { lit = 0.42 * saturate(0.35 + (o.y - Deck + 1.6) * 0.5); paint = half3(0.20, 0.22, 0.24); }
                    if (band > 0.0) paint = lerp(half3(0.05, 0.05, 0.05), half3(0.80, 0.52, 0.10), lerp(haz, 0.5, saturate(foot * 0.6)));
                    col = paint * lit * half3(0.86, 0.95, 1.0) * _Power;
                    float w = frame ? (z - 0.62) * wall : o.y - (Deck - 0.72), s = 0.12 + foot;
                    col += _Trim.rgb * (exp(-w * w / (s * s)) * 0.12 / s * (frame ? 3.2 : 2.2) * _Power);
                }
                else
                {
                    // the room, in its own space
                    float3 r = normalize(mul((float3x3)_ToHall, d)), rs = float3(r.x < 0.0 ? -1.0 : 1.0, r.y < 0.0 ? -1.0 : 1.0, 1.0);
                    float tx = max(Side - o.x * rs.x, 0.0) / max(abs(r.x), 1e-4), ty = max(r.y < 0.0 ? o.y - Deck : Top - o.y, 0.0) / max(abs(r.y), 1e-4), tz = (o.z + End) / max(-r.z, 1e-3);
                    float t = min(tx, min(ty, tz)); float3 h = o + r * t;
                    float foot = px * ((cam + ta) * _Unit + t);
                    col = Hall(h, foot);
                    // the guide lamps in the deck: pulses that run inward
                    if (ty <= t && r.y < 0.0)
                    {
                        float gx = abs(h.x) - 2.15, gz = (frac(h.z * 0.5) - 0.5) * 2.0, run = frac((h.z + _StarTime * 30.0) / 26.0);
                        float g = exp(-gx * gx / (0.03 + foot * foot)) * 0.17 / (0.17 + foot) * lerp(exp(-gz * gz * 9.0), 0.42, saturate(foot * 2.0));
                        col += half3(0.42, 0.80, 1.0) * (g * 6.0 * exp(-run * 4.0));
                    }
                    // from the dark outside the room looks brighter than it does to the eye that has got used to it
                    col *= lerp(1.0, 2.3, smoothstep(25.0, 260.0, cam)) * lerp(half3(1.0, 1.0, 1.0), _Trim.rgb * 1.5, 0.12) * _Power;
                    // burning: smoke lit from within
                    if (_Fire > 0.0)
                    {
                        float2 s = p.xy * _Unit;
                        float n = fnoise3(float3(s * 0.30 + float2(0.0, -_StarTime * 1.6), _StarTime * 0.7)) * 0.6 + fnoise3(float3(s * 0.85 + float2(3.0, -_StarTime * 3.1), _StarTime)) * 0.4;
                        col = lerp(col, lerp(half3(0.55, 0.09, 0.012), half3(2.6, 1.05, 0.26), n * n) * (0.4 + 1.6 * n), _Fire * saturate(0.55 + n));
                    }
                }
                // a machine leaving: its burner lights the room and the armour round the mouth; the curtain that keeps the air in shows at a slant
                float fr = pow(1.0 - ndv, 3.0), lit2 = saturate(_Glow);
                col = col * (1.0 + half3(0.55, 0.95, 1.35) * (1.25 * lit2)) + (half3(0.55, 0.80, 1.0) * (0.10 * lit2) + _Trim.rgb * (fr * 0.35)) * _Power;
                return half4(clamp(col, 0.0, 60.0), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "StarCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4x4 _ToHall; float4 _Size; half4 _Trim; float _Unit, _Power, _Glow, _Fire;
            CBUFFER_END
            float4 vert(float4 p : POSITION) : SV_POSITION { return TransformObjectToHClip(p.xyz); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}

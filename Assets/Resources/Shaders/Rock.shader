// Asteroids (Tools/rocks/rocks.py). The mesh only gives the outline; the ground — its true normals, its tone and its height — lies in pictures that
// cover the rock like a globe. Bare dust without air: no haze, no gloss, no bright rim, and the sun goes out where the height picture stands in its
// way, so that every hollow holds its black shadow.
Shader "Star/Rock"
{
    Properties
    {
        [NoScaleOffset] _Skin ("Normals in the rock's own axes (rgb), tone (a)", 2D) = "gray" {}
        [NoScaleOffset] _Relief ("Height over the middle", 2D) = "gray" {}
        _Squash ("Stretch of the body (xyz), its bend (w)", Vector) = (1, 1, 1, 0)
        _Tint ("Colour of the ground", Color) = (0.63, 0.58, 0.52, 1)
        _Steps ("Steps toward the sun", Float) = 14
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #include "StarCommon.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Squash;
            half4 _Tint;
            float _Steps;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; float3 dirOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            TEXTURE2D(_Skin); SAMPLER(sampler_Skin);
            TEXTURE2D(_Relief); SAMPLER(sampler_Relief);

            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 dir : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.dir = v.dirOS;
                return o;
            }

            float2 Globe(float3 d) { return float2(atan2(d.x, d.z) * 0.15915494 + 0.5, asin(clamp(d.y, -1.0, 1.0)) * 0.31830989 + 0.5); }
            float Height(float3 d, float lod) { return lerp(0.30, 1.50, SAMPLE_TEXTURE2D_LOD(_Relief, sampler_Relief, Globe(d), lod).r); }      // (R0, R1 in rocks.py)
            float3 Place(float3 d, float r)
            {
                float3 p = d * r * _Squash.xyz;
                p.y += _Squash.w * (p.x * p.x - 0.25);
                return p;
            }
            // how far the ground stands above a point, in units of the rock
            float Above(float3 p, float lod)
            {
                p.y -= _Squash.w * (p.x * p.x - 0.25);
                p /= _Squash.xyz;
                float r = length(p);
                return Height(p / max(r, 1e-4), lod) - r;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 d = normalize(i.dir);
                // gradients by hand: the longitude jumps at the date line
                float3 dx = ddx(d), dy = ddy(d);
                float q = max(dot(d.xz, d.xz), 1e-3), c = sqrt(q);
                float2 gx = float2((d.z * dx.x - d.x * dx.z) / q * 0.15915494, dx.y / c * 0.31830989);
                float2 gy = float2((d.z * dy.x - d.x * dy.z) / q * 0.15915494, dy.y / c * 0.31830989);
                half4 t = SAMPLE_TEXTURE2D_GRAD(_Skin, sampler_Skin, Globe(d), gx, gy);
                half3 no = normalize(t.rgb * 2.0 - 1.0);
                half3 N = normalize(mul((float3x3)unity_ObjectToWorld, (float3)no));
                float3 L = _StarSunDir.xyz;
                float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                half ndl = dot(N, L), ndv = max(dot(N, V), 0.06);

                half sun = 0.0;
                if (ndl > 0.0)
                {
                    // toward the sun over the ground, in longer and longer strides
                    float3 Lo = normalize(mul((float3x3)unity_WorldToObject, L));
                    float px = max(length(gx), length(gy)) * 1024.0, lod0 = max(0.0, log2(max(px, 1e-4)));
                    float3 p0 = Place(d, Height(d, lod0)) + no * 0.005;
                    float jit = frac(52.9829189 * frac(dot(i.positionCS.xy, float2(0.06711056, 0.00583715))));
                    float shade = 0.0;
                    int n = (int)(_Steps + 0.5);
                    [loop] for (int k = 0; k < n; k++)
                    {
                        float s = 0.010 * pow(abs(k + 0.6 + 0.8 * jit), 1.5);
                        float over = Above(p0 + Lo * s, max(lod0, log2(max(s * 60.0, 1.0))));
                        shade = max(shade, over / (0.003 + s * 0.045));
                        if (shade > 1.0 || s > 1.3) break;
                    }
                    // airless ground: nearly as bright toward its edge as in the middle (Lommel–Seeliger), a little of the old Lambert with it
                    sun = (ndl / (ndl + ndv) * 1.12 + ndl * 0.42) * (1.0 - saturate(shade));
                }
                half3 ground = _Tint.rgb * (0.16 + 1.00 * t.a);
                half3 col = ground * _StarSunCol.rgb * (sun * 0.50);
                col += ground * (_StarFillCol.rgb * (saturate(dot(N, _StarFillDir.xyz) * 0.7 + 0.3) * 0.35) + lerp(_StarAmbGround.rgb, _StarAmbSky.rgb, N.y * 0.5 + 0.5) * 0.10);
                return half4(clamp(col, 0.0, 60.0), 1.0);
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
            #pragma multi_compile_instancing
            float4 vert(Attributes v) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(v); return TransformObjectToHClip(v.positionOS.xyz); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct V2 { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; };
            V2 vert(Attributes v)
            {
                V2 o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldDir(v.dirOS);
                return o;
            }
            half4 frag(V2 i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}

#ifndef STAR_COMMON_INCLUDED
#define STAR_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

// Globals set from Gfx.cs
half4 _StarAmbSky;      // ambient from above (nebula light)
half4 _StarAmbGround;   // ambient from below
half4 _StarFillCol;     // unshadowed fill light (planet shine), rgb
float4 _StarFillDir;    // direction TO the fill light
half4 _StarRimCol;      // rim tint, a = strength
float4 _StarSunDir;     // direction TO the sun
half4 _StarSunCol;
float _StarTime;        // game time (stops while paused)

float fhash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float fhash3(float3 p)
{
    p = frac(p * 0.3183099 + float3(0.1, 0.17, 0.23));
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float3 fhash33(float3 p)
{
    return float3(fhash3(p), fhash3(p + 11.3), fhash3(p + 27.7));
}

float fnoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(fhash(i), fhash(i + float2(1, 0)), f.x), lerp(fhash(i + float2(0, 1)), fhash(i + float2(1, 1)), f.x), f.y);
}

float fnoise3(float3 p)
{
    float3 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = lerp(lerp(fhash3(i), fhash3(i + float3(1, 0, 0)), f.x), lerp(fhash3(i + float3(0, 1, 0)), fhash3(i + float3(1, 1, 0)), f.x), f.y);
    float b = lerp(lerp(fhash3(i + float3(0, 0, 1)), fhash3(i + float3(1, 0, 1)), f.x), lerp(fhash3(i + float3(0, 1, 1)), fhash3(i + float3(1, 1, 1)), f.x), f.y);
    return lerp(a, b, f.z);
}

float ffbm3(float3 p)
{
    float v = 0.0, a = 0.5;
    for (int k = 0; k < 4; k++) { v += a * fnoise3(p); p = p * 2.03 + 17.7; a *= 0.5; }
    return v;
}

float ffbm(float2 p)
{
    float v = 0.0, a = 0.5;
    for (int k = 0; k < 4; k++) { v += a * fnoise(p); p = p * 2.03 + 17.7; a *= 0.5; }
    return v;
}

// Honeycomb, cells one unit wide: x = how far inside its cell a point lies (0 on the border, 0.5 in the middle), y = a random number per cell
float2 StarHex(float2 p)
{
    const float2 s = float2(1.0, 1.7320508);
    float4 c = floor(float4(p, p - float2(0.5, 1.0)) / s.xyxy) + 0.5;
    float4 h = float4(p - c.xy * s, p - (c.zw + 0.5) * s);
    bool a = dot(h.xy, h.xy) < dot(h.zw, h.zw);
    float2 g = abs(a ? h.xy : h.zw), id = a ? c.xy : c.zw + 0.5;
    return float2(0.5 - max(dot(g, s * 0.5), g.x), fhash(id * 1.7 + 3.1));
}
// its borders as lines of a given width, melting into their average once they are finer than a pixel (aa = cells per pixel)
float StarHexLine(float2 h, float w, float aa)
{
    float l = 1.0 - smoothstep(w, w + max(aa * 1.3, w * 1.2), h.x);
    return lerp(l, w * 4.0, saturate(aa * 2.4 - 0.5));
}

static half StarLocalAmt = 1.0;      // set to 0 by surfaces that live outside the battle's space (the cockpit)
static half StarLift = 1.0;          // more light from planet and sky on the shaded sides (ships)

#include "StarBay.hlsl"

// Sun (shadowed) + planet fill + ambient + local lights + rim. Space is dark, so the rim and fill keep silhouettes readable.
half3 StarLight(half3 albedo, half3 N, float3 positionWS, float2 screenUV, float4 shadowCoord, half gloss, half shine, half rimAmt)
{
    half3 V = normalize(GetWorldSpaceViewDir(positionWS));
    half ao = 1.0;
#if defined(_SCREEN_SPACE_OCCLUSION)
    ao = SampleAmbientOcclusion(screenUV);
#endif
    half3 ambient = lerp(_StarAmbGround.rgb, _StarAmbSky.rgb, N.y * 0.5 + 0.5) * (ao * StarLift);

    Light mainLight = GetMainLight(shadowCoord);
    half3 hall = 0, col = 0;
    if (_StarBayA.x > 0.5)
    {
        // while the hall is on, the light that casts shadows stands for its lamps
        if (StarBayW > 0.001) hall = albedo * StarBayDiffuse(mul((float3x3)_StarBayM, N), mainLight.shadowAttenuation, ao);
        // beyond the mouth the battle has its own sun; close to the mouth the flagship herself may stand in its way
        mainLight.direction = _StarSunDir.xyz; mainLight.color = _StarSunCol.rgb;
        mainLight.shadowAttenuation = _StarBaySun.z > 0.0 ? 1.0 : lerp(1.0, 0.08, saturate(1.6 - length(StarBayP) / 110.0));
    }
    if (StarBayW < 0.999)
    {
    half ndl = dot(N, mainLight.direction);
    half wrapLit = smoothstep(-0.06, 0.5, ndl);
    half sh = mainLight.shadowAttenuation * mainLight.distanceAttenuation;
    half3 diffuse = mainLight.color * (wrapLit * sh);
    half3 spec = 0;
    half3 H = normalize(mainLight.direction + V);
    spec += mainLight.color * pow(saturate(dot(N, H)), shine) * gloss * sh * saturate(ndl * 4.0);

    half fd = saturate(dot(N, _StarFillDir.xyz) * 0.6 + 0.4);
    diffuse += _StarFillCol.rgb * (fd * ao * StarLift);

#if defined(_ADDITIONAL_LIGHTS)
    InputData inputData = (InputData)0;
    inputData.positionWS = positionWS;
    inputData.normalizedScreenSpaceUV = screenUV;
    uint pixelLightCount = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(pixelLightCount)
        Light light = GetAdditionalLight(lightIndex, positionWS, half4(1, 1, 1, 1));
        half d = dot(N, light.direction);
        half w = saturate(d * 0.75 + 0.25);
        half3 lc = light.color * (light.distanceAttenuation * StarLocalAmt);
        diffuse += lc * w;
        half3 H2 = normalize(light.direction + V);
        spec += lc * pow(saturate(dot(N, H2)), shine) * gloss;
    LIGHT_LOOP_END
#endif

    // at a glancing angle paint turns into a mirror: of the sky (faint), of the planet, and of the glare round the sun
    half fres = pow(1.0 - saturate(dot(N, V)), 3.5);
    half3 R = reflect(-V, N);
    half toSun = saturate(dot(R, _StarSunDir.xyz) * 0.5 + 0.5), toPlanet = saturate(dot(R, _StarFillDir.xyz) * 0.5 + 0.5);
    half3 seen = _StarRimCol.rgb * (0.20 + 0.85 * toSun * toSun * toSun) + _StarFillCol.rgb * (1.6 * toPlanet * toPlanet * toPlanet);
    col = albedo * (ambient + diffuse) + spec + seen * (fres * rimAmt * _StarRimCol.a * lerp(0.45, 1.0, saturate(dot(albedo, half3(0.3, 0.5, 0.2)) * 4.0)) * ao);
    }
    return lerp(col, hall, StarBayW);
}

#endif

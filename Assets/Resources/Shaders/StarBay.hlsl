#ifndef STAR_BAY_INCLUDED
#define STAR_BAY_INCLUDED

// The launch hall inside the flagship (LaunchBay.cs; model: Tools/blender/launchbay.py). Its lamps hang in even rows, so what they throw on a
// surface, and what a polished surface shows of them, is worked out from the rows themselves: no light sources, nothing baked.
// Hall space, metres: x right, y up, z outward, origin in the middle of the mouth; deck at -2.4, girders from 6.2 up, lamps at 5.6 every 8 m.
float4x4 _StarBayM;      // world → hall
float4 _StarBayA;        // x: on, y: lamps 0..1, z: burner, w: z of the jet pipe
float4 _StarBayB;        // x: how far the wave of the guide lamps has run (m), y: signals (0..1 counting, 2 = go), z: how much the pilot's seat is inside, w: haze per metre
float4 _StarBaySun;      // direction to the sun, hall space
half4 _StarBaySky;       // what stands before the mouth, on average

static half StarBayW = 0.0;        // this pixel's share of the hall's light
static float3 StarBayP = 0.0;      // its place in the hall

static const float BayLampY = 5.6;
static const half3 BayCool = half3(0.84, 0.94, 1.00), BayWarm = half3(1.00, 0.80, 0.56);

float StarBayBox(float3 b)         // 1 inside the hall, fading out across the mouth
{
    return step(abs(b.x), 27.5) * step(-3.0, b.y) * step(b.y, 8.4) * step(-114.0, b.z) * smoothstep(0.8, -1.8, b.z);
}
void StarBayAt(float3 pWS) { StarBayP = mul(_StarBayM, float4(pWS, 1.0)).xyz; StarBayW = StarBayBox(StarBayP); }
void StarBaySeat() { StarBayP = float3(0.0, 1.5, _StarBayA.w + 7.7); StarBayW = _StarBayB.z; }       // cockpit surfaces live in a space of their own: lit as where the pilot sits

// the lamps let into the deck along the track: lights running toward the mouth, all of them burning once the way is clear
half StarBayWave(float z)
{
    float u = frac((_StarBayB.x - z) / 26.0) * 26.0;                 // metres behind the head of a pulse
    float run = exp(-u * 0.22) + exp(-(26.0 - u) * 1.6);
    return lerp(0.10 + 0.95 * run, 1.0, saturate(_StarBayB.y - 1.0));
}
half3 StarBaySignal() { return lerp(half3(1.0, 0.10, 0.05), half3(0.14, 1.0, 0.34), saturate(_StarBayB.y - 1.0)); }

// how open the mouth is for a ray that meets its plane at q (w: softness)
float StarBayMouth(float2 q, float w)
{
    float2 d = abs(q - float2(0.0, 0.35)) - float2(14.5 - 2.2, 4.95 - 2.2);      // rounded corners above; those below lie under the deck
    float r = length(max(d, 0.0)) + min(max(d.x, d.y), 0.0) - 2.2;
    return smoothstep(w, -w, r) * smoothstep(-2.4 - w, -2.4 + w, q.y);
}

half3 StarBayDiffuse(half3 n, half shadow, half ao)
{
    float3 b = StarBayP;
    float lamp = _StarBayA.y;
    // the four rows of lamps: the nearest three of each
    float4 dx = float4(-18.0, -5.2, 5.2, 18.0) - b.x;
    float dy = BayLampY - b.y, k0 = round(b.z * 0.125);
    float2 sum = 0.0;
    for (int k = -1; k <= 1; k++)
    {
        float kz = k0 + k;
        if (kz > -0.5 || kz < -14.5) continue;
        float dz = kz * 8.0 - b.z;
        float4 d2 = dx * dx + dy * dy + dz * dz + 0.05, inv = rsqrt(d2);
        float4 ndl = saturate((n.x * dx + n.y * dy + n.z * dz) * inv * 0.86 + 0.14);
        float4 down = smoothstep(0.02, 0.42, dy * inv), win = saturate(1.0 - d2 / 340.0);          // the shades throw it downward
        float4 w = ndl * (down * win * win * 72.0 / (12.0 + d2) + win * 1.5 / (1.5 + d2));
        sum += float2(w.y + w.z, w.x + w.w);
    }
    half occ = lerp(1.0, lerp(0.34, 1.0, shadow), saturate(n.y * 1.6));                          // shadows fall straight down
    half3 c = (BayCool * sum.x + BayWarm * (sum.y * 0.92)) * (lamp * occ);
    // light going round the room
    c += lerp(half3(0.120, 0.122, 0.122), half3(0.080, 0.088, 0.098), n.y * 0.5 + 0.5) * (lamp * ao);
    // strip lights on the pillars, low and close to the lane
    {
        float s = b.x > 0.0 ? 1.0 : -1.0;
        float3 l = float3(s * 10.0 - b.x, clamp(b.y, -0.6, 3.7) - b.y, (clamp(round((-b.z - 12.0) / 16.0), 0.0, 6.0) * -16.0 - 12.0) - b.z);
        float d2 = dot(l, l) + 0.05;
        c += BayCool * (lamp * step(abs(b.x), 10.0) * saturate(dot(n, l) * rsqrt(d2) * 0.8 + 0.2) * 1.5 / (1.0 + d2 * 0.55));
    }
    // the open mouth: sky and planet, and the sun itself where it reaches in
    {
        float3 l = float3(clamp(b.x, -11.0, 11.0) - b.x, clamp(b.y, -1.0, 4.0) - b.y, -b.z);
        float d2 = dot(l, l);
        c += _StarBaySky.rgb * (saturate(dot(n, l) * rsqrt(max(d2, 1e-3)) * 0.7 + 0.3) * 223.0 / (223.0 + 3.1 * d2) * 1.6);
        if (_StarBaySun.z > 0.03)
        {
            float t = -b.z / _StarBaySun.z;
            c += _StarSunCol.rgb * (saturate(dot(n, _StarBaySun.xyz)) * StarBayMouth(b.xy + _StarBaySun.xy * t, 0.06 + 0.012 * t) * step(0.0, t));
        }
    }
    // the burner
    {
        float3 l = float3(0.0, -0.1, _StarBayA.w - 1.6) - b;
        float d2 = dot(l, l);
        c += half3(0.34, 0.76, 1.0) * (_StarBayA.z * saturate(dot(n, l) * rsqrt(max(d2, 1e-3)) * 0.8 + 0.2) * saturate(1.0 - d2 / 1600.0) * 3.2 / (2.0 + d2 * 0.11));
    }
    // signal lamps over the lane
    {
        float3 l = float3((b.x > 0.0 ? 4.35 : -4.35) - b.x, 5.45 - b.y, -20.4 - b.z);
        float d2 = dot(l, l) + 0.05;
        c += StarBaySignal() * (saturate(dot(n, l) * rsqrt(d2)) * smoothstep(0.0, 1.5, l.z) * 2.2 / (1.0 + d2 * 0.16) * saturate(_StarBayB.y * 2.0));
    }
    // pools round the guide lamps in the deck
    if (b.y < -2.1)
    {
        float2 q = float2(abs(b.x) - 2.15, frac(b.z * 0.5) * 2.0 - 1.0);
        c += half3(0.52, 0.80, 1.0) * (exp(-dot(q, q) * 3.4) * 1.5 * StarBayWave(b.z) * step(abs(b.z + 56.0), 56.0));
    }
    return c;
}

// what a surface mirrors when the view runs on along r: rows of lamps, strip lights, the mouth, pale walls and ceiling over a dark deck
half3 StarBayMirror(float3 r, float rough, float graze)
{
    float3 b = StarBayP;
    float lamp = _StarBayA.y;
    half3 c = lerp(half3(0.020, 0.022, 0.026), half3(0.115, 0.118, 0.118), smoothstep(-0.12, 0.30, r.y)) * lamp;
    float side = rough * graze;                                             // a rough mirror smears along the line of sight, hardly across it
    if (r.y > 0.02 && b.y < BayLampY - 0.2)
    {
        float t = (BayLampY - b.y) / r.y;
        if (t < 260.0)
        {
            float2 q = b.xz + r.xz * t;
            float wx = 0.42 + side * t, wz = 0.42 + rough * t / max(r.y, 0.12);
            float dz = q.y - clamp(round(q.y * 0.125), -14.0, -1.0) * 8.0;
            float2 dx = (abs(q.x) - float2(5.2, 18.0)) / wx;
            float2 g = exp(-dx * dx - dz * dz / (wz * wz)) * (0.1764 / (wx * wz));
            // (when the smear is longer than the distance between two lamps the row runs together)
            g += exp(-dx * dx) * (0.1764 / wx * 1.77 / 8.0) * saturate(wz / 8.0 - 0.35) * step(q.y, 0.0) * step(-116.0, q.y);
            c += (BayCool * g.x + BayWarm * g.y) * (17.0 * lamp);
        }
    }
    if (abs(b.x) < 9.9 && abs(r.x) > 0.01)
    {
        float s = r.x > 0.0 ? 1.0 : -1.0, t = (s * 10.05 - b.x) / r.x;
        if (t < 200.0)
        {
            float2 q = b.yz + r.yz * t;
            float w = 0.09 + side * t, wy = 0.15 + rough * t;
            float dz = q.y + 12.0 + 16.0 * clamp(round((-q.y - 12.0) / 16.0), 0.0, 6.0), dy = max(abs(q.x - 1.55) - 2.15, 0.0);
            c += BayCool * (exp(-dz * dz / (w * w) - dy * dy / (wy * wy)) * (0.09 / w) * 9.0 * lamp);
        }
    }
    if (r.z > 0.02 && b.z < -0.4)
    {
        float t = -b.z / r.z;
        c = lerp(c, _StarBaySky.rgb * 1.5, StarBayMouth(b.xy + r.xy * t, 0.12 + rough * t));
    }
    {
        // signal lamps
        float3 l = float3((r.x + b.x * 0.02 > 0.0 ? 4.35 : -4.35) - b.x, 5.45 - b.y, -20.4 - b.z);
        float d = length(l), a = 1.0 - dot(r, l / max(d, 1e-3));
        float w = rough * rough * 0.5 + 0.0012;
        c += StarBaySignal() * (exp(-a / w) * min(0.0035 / w, 1.0) * 7.0 * step(0.5, l.z) * saturate(_StarBayB.y * 2.0));
    }
    return c;
}

// the air of the hall between here and there
half3 StarBayAir(half3 c, float dist)
{
    half h = (1.0 - exp(-dist * _StarBayB.w)) * StarBayW;
    return lerp(c, (half3(0.105, 0.120, 0.138) + StarBaySignal() * 0.012) * _StarBayA.y, h);
}

#endif

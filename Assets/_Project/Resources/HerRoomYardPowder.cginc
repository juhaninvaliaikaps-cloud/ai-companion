#ifndef HAPPI_HER_ROOM_YARD_POWDER
#define HAPPI_HER_ROOM_YARD_POWDER

sampler2D _SnowBanks, _PowderDensity;
float _DrawSnowBanks;
// Map pixels, with y increasing toward the bottom of the picture.
static const float2 YardDownwind = float2(1.0, -0.12);

// Coordinates use the same top-left 1152 x 864 map as the yard's collision art.
static const float4 SnowBankBounds[3] = {
    float4(418.0, 328.0, 95.0, 33.0),
    float4(978.0, 625.0, 87.0, 36.0),
    float4(899.0, 356.0, 97.0, 35.0)
};

static const float2 SnowBankCrests[3] = {
    float2(0.35, 0.26), float2(0.30, 0.19), float2(0.19, 0.30)
};

float WindLee(float2 pixel, float2 center, float2 size)
{
    float2 offset = (pixel - center) / size;
    return saturate(1.0 - dot(offset, offset));
}

float YardWindExposure(float2 pixel)
{
    // The lake opens up to the prevailing wind. The forest edges and the lee of
    // the sauna, woodshed and cabin protect the clearings downwind of them.
    float lakeBreeze = 1.0 - smoothstep(320.0, 628.0, pixel.y);
    float clearing = smoothstep(30.0, 205.0, pixel.x) * (1.0 - smoothstep(935.0, 1140.0, pixel.x));
    float lee = max(WindLee(pixel, float2(507.0, 544.0), float2(121.0, 101.0)),
                    WindLee(pixel, float2(1050.0, 570.0), float2(106.0, 81.0)));
    lee = max(lee, WindLee(pixel, float2(782.0, 832.0), float2(131.0, 78.0)));
    return lerp(0.34, 0.91, lakeBreeze) * lerp(0.64, 1.0, clearing) * (1.0 - 0.56 * lee);
}

// R is branch flexibility, G is weighted phase, B is weighted foliage
// type (spruce, deciduous, shrub), and A is the loose snow on that branch.
float VegetationPhase(half4 branch)
{
    return branch.g / max(0.008, branch.r) * 6.28319;
}

float VegetationType(half4 branch)
{
    return saturate(branch.b / max(0.008, branch.r));
}

float VegetationTempo(float type)
{
    return lerp(1.43, 2.45, type);
}

float2 VegetationBend(half4 branch, float2 pixel, float time, float gust, float exposure)
{
    float type = VegetationType(branch);
    float phase = VegetationPhase(branch);
    float clock = time * VegetationTempo(type) + phase;
    float sway = sin(clock);
    float flutter = sin(clock * 2.07 + phase * 0.39);
    float strength = (0.50 + 4.25 * gust) * lerp(0.57, 1.0, exposure) * branch.r;
    strength *= lerp(1.0, 0.68, type);
    float push = (0.41 + 0.34 * sway + 0.18 * flutter) * strength;
    float rebound = (sway * 0.17 + flutter * 0.13) * sin(phase + 0.8) * strength;
    float birch = smoothstep(0.25, 0.43, type) * (1.0 - smoothstep(0.62, 0.83, type));
    float bush = smoothstep(0.70, 0.90, type);
    float twig = smoothstep(0.14, 0.67, branch.r);
    float twigResponse = birch * twig * smoothstep(0.49, 0.95, gust) * branch.r;
    float twigFlutter = sin(clock * 2.74 + phase * 0.63);
    push += twigResponse * (2.65 + sway * 1.85 + twigFlutter * 1.95);
    rebound += twigResponse * (sway * 0.64 + twigFlutter * 1.04) * sin(phase + 0.8);

    // Neighboring lobes have their own flutter and lean together when a
    // gust reaches the crown. The baked weights taper to zero at the base.
    float lobe = sin(time * 2.38 - dot(pixel, float2(0.037, 0.024)));
    float bushResponse = bush * smoothstep(0.31, 0.92, gust) * branch.r;
    push += bushResponse * (3.45 + lobe * 2.65 + flutter * 1.04);
    rebound += bushResponse * (lobe * 0.96 + flutter * 0.58);
    return YardDownwind * push + float2(-YardDownwind.y, YardDownwind.x) * rebound;
}

float SunlitSnowGlint(float2 pixel, float time, float travel)
{
    float2 grid = pixel / 7.0;
    float2 cell = floor(grid);
    float seed = Hash(cell + 19.7);
    float2 center = 0.22 + 0.56 * float2(seed, Hash(cell + 75.1));
    float2 offset = (frac(grid) - center) * 7.0;
    // Separate small crystals are anchored in the snow. Screen-space smoothing
    // keeps them from flickering as the player walks past.
    float footprint = max(0.36, length(fwidth(pixel)) * 0.53);
    float crystal = 1.0 - smoothstep(0.22, 0.92 + footprint, length(offset));
    float pulse = 0.5 + 0.5 * sin(time * (1.05 + seed * 0.5) + travel * 0.14 + Hash(cell + 2.4) * 6.28319);
    return crystal * smoothstep(0.955, 0.995, seed) * smoothstep(0.58, 0.99, pulse);
}

half3 SnowBankArt(float2 pixel, half3 ground, float groundCoverage)
{
    [unroll] for (int i = 0; i < 3; i++)
    {
        float4 bounds = SnowBankBounds[i];
        float2 local = (pixel - bounds.xy) / bounds.zw;
        if (all(local >= 0.0) && all(local < 1.0))
        {
            // Samples inside the gutters so filtered edges never pick up the next bank.
            half4 bank = tex2D(_SnowBanks, float2((i + local.x) / 3.0, 1.0 - local.y));
            // Treat the sprite as snow relief over the local paint. Preserve the ground's
            // grain and color, and taper the shading where each drift meets the old snow.
            half3 normalized = bank.rgb / half3(0.86, 0.865, 0.94);
            half relief = clamp(dot(normalized, half3(0.25, 0.60, 0.15)), 0.69, 1.08);
            float crest = 1.0 - smoothstep(0.43, 0.78, local.y);
            float tail = 1.0 - smoothstep(0.72, 0.98, local.x);
            float mixAmount = bank.a * lerp(0.08, 0.78, crest) * lerp(0.30, 1.0, tail) * groundCoverage;
            return ground * lerp(1.0, relief, mixAmount);
        }
    }

    return ground;
}

float PowderGrains(float2 position, float2 spacing, float spread, float seed)
{
    float2 grid = position / spacing;
    float2 cell = floor(grid);
    float random = Hash(cell + seed);
    float2 jitter = float2(Hash(cell + seed + 21.3), Hash(cell + seed * 1.91));
    float2 offset = (frac(grid) - (0.22 + 0.56 * jitter)) * spacing;
    float2 radii = float2(0.75 + 2.45 * spread, 0.42 + 0.48 * jitter.y);
    float2 ellipse = offset / radii;
    float distance = dot(ellipse, ellipse);
    return (1.0 - smoothstep(0.12, 1.6, distance)) * smoothstep(0.48, 0.90, random);
}

float2 PowderWindCoordinates(float2 pixel)
{
    return float2(pixel.x, pixel.y - YardDownwind.y * pixel.x);
}

half3 IcePowder(half3 paint, float2 wind, float mask, float travel, float gust, float sun, float day)
{
    // Exposed ice has an almost continuous, low sheet. Long narrow ripples
    // overtake each other and thin out at the fixed waterline.
    float2 slow = wind - float2(45.0 * travel, 0.0);
    float2 fast = wind - float2(70.0 * travel + 127.0, 0.0);
    half3 eddy = tex2D(_PowderDensity, slow / float2(600.0, 145.0)).rgb;
    float2 curl = float2(29.0, 13.0) * (eddy.bg - 0.5);
    float ribbons = tex2D(_PowderDensity, (fast + curl) / float2(495.0, 69.0)).r;
    float sheet = smoothstep(0.30, 0.72, eddy.g * 0.43 + ribbons * 0.57);
    float bands = smoothstep(0.36, 0.76, ribbons) * (0.32 + 0.68 * sheet);
    float strength = mask * (0.43 + 0.57 * gust);
    paint *= 1.0 - strength * sheet * (0.031 + (0.13 + 0.035 * gust) * sun);
    half3 veil = lerp(half3(0.34, 0.46, 0.66), half3(0.96, 0.984, 1.0), day);
    float grains = PowderGrains(fast + curl, float2(13.6, 5.2), 0.52 + 0.45 * gust, 27.1);
    float frost = bands * (0.040 + 0.41 * sun) + grains * (0.028 + 0.47 * sun);
    return lerp(paint, veil, strength * frost);
}

half3 GroundPowder(half3 paint, float2 wind, float mask, float exposure, float travel, float gust, float sun, float day)
{
    // Behind the buildings and treeline only intermittent, short ribbons make
    // it through. All of them still travel with the same wind as the lake.
    float2 slow = wind - float2(29.0 * travel + 41.0, 0.0);
    half3 eddy = tex2D(_PowderDensity, slow / float2(365.0, 132.0)).rgb;
    float2 curl = (eddy.gb - 0.5) * float2(22.0, 17.0);
    float2 flow = wind - float2(44.0 * travel, 0.0) + curl;
    half3 wisp = tex2D(_PowderDensity, flow / float2(238.0, 63.0)).rgb;
    float ribbons = smoothstep(0.35, 0.73, 0.45 * eddy.b + 0.55 * wisp.r);
    float pockets = smoothstep(0.31, 0.72, eddy.r + 0.19 * gust);
    float strength = mask * exposure * (0.13 + 1.17 * smoothstep(0.16, 0.90, gust));
    float moving = ribbons * pockets * strength;
    paint *= 1.0 - moving * (0.032 + 0.21 * sun);
    half3 dust = lerp(half3(0.25, 0.35, 0.55), half3(0.98, 0.989, 1.0), day);
    float grains = PowderGrains(flow, float2(9.7, 5.2), gust * 0.56, 58.2);
    return lerp(paint, dust, moving * ((0.04 + 0.35 * sun) + grains * (0.05 + 0.83 * sun)));
}

float SnowBankPowder(float2 pixel, float2 wind, float gust, float travel)
{
    [unroll] for (int i = 0; i < 3; i++)
    {
        float4 bounds = SnowBankBounds[i];
        float2 crest = bounds.xy + SnowBankCrests[i] * bounds.zw;
        float exposure = YardWindExposure(crest);
        float2 offset = pixel - crest;
        float reach = lerp(34.0, 75.0, exposure) * lerp(0.76, 1.0, gust);
        UNITY_BRANCH
        if (offset.x >= -11.0 && offset.x <= reach && abs(offset.y) <= 23.0)
        {
            float age = saturate(offset.x / reach);
            float lift = -15.0 * age * (1.0 - age) + age * age * 10.0;
            float height = offset.y - YardDownwind.y * offset.x - lift;
            float wake = (1.0 - smoothstep(0.08, 1.0, abs(height) / lerp(4.5, 14.0, age)))
                * smoothstep(-11.0, 6.0, offset.x) * (1.0 - smoothstep(0.22, 1.0, age));
            float2 flow = wind - float2(42.0 * travel, 0.0);
            half3 density = tex2D(_PowderDensity, flow / float2(198.0, 69.0)).rgb;
            float wisps = smoothstep(0.26, 0.76, density.r * 0.49 + density.g * 0.51);
            float grains = PowderGrains(flow + 10.0 * (density.bg - 0.5), float2(8.9, 4.6), age, 41.1);
            return wake * smoothstep(0.29, 0.91, gust * lerp(0.74, 1.0, exposure))
                * (wisps * 0.70 + grains * (0.24 + 0.41 * wisps));
        }
    }

    return 0.0;
}

float2 VegetationPowder(float2 pixel, float2 wind, float time, float gust, float travel, float exposure)
{
    // Trace backwards to real branch tips at a few ages. Shrubs shed close to
    // their tops, while conifer powder remains airborne farther downwind.
    float2 air = wind - travel * float2(45.0, 12.0);
    float phaseJitter = 0.08 + 0.19 * Hash(floor(pixel * float2(0.029, 0.047)));
    float threshold = gust * lerp(0.84, 1.0, exposure);
    float release = 0.0;
    [unroll] for (int i = 0; i < 3; i++)
    {
        float age = phaseJitter + i * 0.28;
        float distance = (28.0 + 51.0 * gust) * age;
        float fall = age * (32.0 * age - 8.5);
        float2 source = pixel - YardDownwind * distance - float2(0.0, fall);
        half4 branch = tex2D(_VegetationWind, float2(source.x / 1152.0, 1.0 - source.y / 864.0));
        float type = VegetationType(branch);
        float recoil = sin(time * VegetationTempo(type) + VegetationPhase(branch) - 2.30 * age + 0.68);
        float shake = smoothstep(-0.15, 0.72, recoil);
        float life = 1.0 - smoothstep(0.18, lerp(1.07, 0.59, type), age);
        float load = smoothstep(0.026, lerp(0.44, 0.33, type), branch.a);
        float lift = smoothstep(lerp(0.16, 0.24, type), lerp(0.71, 0.83, type), threshold);
        release += load * shake * life * lift;
    }

    UNITY_BRANCH
    if (release < 0.003)
        return 0.0;

    half3 swirl = tex2D(_PowderDensity, air / float2(216.0, 93.0)).rgb;
    float wisp = smoothstep(0.34, 0.77, swirl.r * 0.60 + swirl.g * 0.40);
    float2 curl = 16.0 * (swirl.gb - 0.5);
    float grain = PowderGrains(air + curl, float2(7.7, 5.3), gust * 0.73, 84.9);
    float finer = PowderGrains(air + curl * 0.71 - float2(travel * 13.0, 0.0),
        float2(9.3, 5.7), gust * 0.54, 38.3);
    return saturate(release) * float2(wisp * 0.43, saturate(grain * 0.86 + finer * 0.64));
}

#endif

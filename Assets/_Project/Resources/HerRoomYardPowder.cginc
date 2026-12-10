#ifndef HAPPI_HER_ROOM_YARD_POWDER
#define HAPPI_HER_ROOM_YARD_POWDER

sampler2D _SnowBanks;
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

// Bright branches on the same three spruce crowns used by the sway mask.
static const float2 SprucePowderStarts[3] = {
    float2(89.0, 304.0), float2(939.0, 110.0), float2(88.0, 773.0)
};

// Snow on the roof slopes and leeward eaves. The lower roof positions
// are on the main cabin and the upper pair is on the red sauna.
static const float2 RoofPowderStarts[4] = {
    float2(427.0, 456.0), float2(480.0, 491.0),
    float2(704.0, 771.0), float2(758.0, 811.0)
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

float2 SpruceBranchBend(half4 branches, float2 pixel, float time, float gust)
{
    float3 tips = branches.rgb;
    float weight = max(tips.r, max(tips.g, tips.b));
    // The alpha stores phase multiplied by weight. Dividing keeps the timing
    // constant even as the feather brings the displacement down to zero.
    float phase = branches.a / max(0.008, weight) * 6.28319;
    float slow = sin(time * 1.75 + phase);
    float flutter = sin(time * 3.40 + phase * 1.33);
    float strength = lerp(0.75, 4.9, gust) * lerp(0.54, 1.0, YardWindExposure(pixel));
    float push = dot(tips, float3(0.94, 1.0, 0.48)) * (0.49 + slow * 0.34 + flutter * 0.15);
    float lift = dot(tips, float3(-0.88, 0.90, 0.81)) * (slow * 0.15 + flutter * 0.10);
    return (YardDownwind * push + float2(-YardDownwind.y, YardDownwind.x) * lift) * strength;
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

float2 LiftedPowder(float2 pixel, float2 source, float reach, float settle, float seed, float gust, float travel, float exposure)
{
    reach *= lerp(0.51, 1.0, exposure);
    float2 local = pixel - source;
    // Most pixels are outside a plume. Leave its origin and trajectory in map space.
    UNITY_BRANCH
    if (local.x < -11.0 || local.x > reach + 24.0 || abs(local.y) > 39.0)
        return 0.0;

    float2 result = 0.0;
    [unroll] for (int i = 0; i < 3; i++)
    {
        float clock = travel * lerp(0.31, 0.58, exposure) + seed + i * 0.356;
        float phase = frac(clock);
        float shape = Hash(float2(floor(clock) + seed * 11.0, i + 19.0));
        float x = reach * phase * (0.77 + 0.23 * shape);
        // The gust lifts powder before it fans out and loses height. Snow shed from
        // branches settles more steeply than the powder skimming over a bank.
        float height = -sin(phase * 3.14159) * (8.0 + shape * 5.0) + settle * phase * phase;
        float2 offset = local - (YardDownwind * x + float2(0.0, height));
        float2 radius = float2(8.5 + phase * 24.0, 3.6 + phase * 8.8);
        float2 ellipse = offset / radius;
        float cloud = saturate(1.0 - dot(ellipse, ellipse));

        float2 grains = offset / float2(8.0, 3.4);
        float2 cell = floor(grains);
        float grainSeed = Hash(cell + seed * 43.0 + i * 17.0);
        float2 grain = (frac(grains) - float2(0.5, 0.27 + 0.46 * grainSeed)) * float2(2.1, 4.2);
        float fleck = saturate(1.0 - dot(grain, grain)) * smoothstep(0.50, 0.87, grainSeed);
        float life = smoothstep(0.0, 0.09, phase) * (1.0 - smoothstep(0.36, 1.0, phase));
        result += life * float2(0.30 * cloud * cloud, 1.09 * fleck * cloud) * (0.65 + shape * 0.35);
    }

    return saturate(result * smoothstep(0.19, 0.79, gust * lerp(0.59, 1.0, exposure)));
}

float2 YardLiftedPowder(float2 pixel, float gust, float travel)
{
    float2 amount = 0.0;
    [unroll] for (int i = 0; i < 3; i++)
    {
        if (_DrawSnowBanks > 0.5)
        {
            float4 bounds = SnowBankBounds[i];
            float2 bank = bounds.xy + SnowBankCrests[i] * bounds.zw;
            amount += LiftedPowder(pixel, bank, 92.0, 10.0, 0.127 + i * 0.235, gust, travel, YardWindExposure(bank));
        }
        float2 spruce = SprucePowderStarts[i];
        amount += LiftedPowder(pixel, spruce, 75.0, 24.0, 0.347 + i * 0.241, gust, travel, YardWindExposure(spruce));
    }

    return saturate(amount);
}

float2 RoofLiftedPowder(float2 pixel, float gust, float travel)
{
    // The roofs are above the sheltered ground wind. Wait for a gust strong
    // enough to strip the loose crystals, then let them settle beyond the eaves.
    float lift = smoothstep(0.47, 0.83, gust);
    bool atSauna = all(pixel >= float2(416.0, 417.0)) && all(pixel <= float2(601.0, 530.0));
    bool atCabin = all(pixel >= float2(693.0, 732.0)) && all(pixel <= float2(882.0, 850.0));
    UNITY_BRANCH
    if (lift <= 0.001 || !(atSauna || atCabin))
        return 0.0;

    float2 powder = 0.0;
    [unroll] for (int i = 0; i < 4; i++)
        powder += LiftedPowder(pixel, RoofPowderStarts[i], 98.0, 31.0, 0.195 + i * 0.193, gust, travel, 0.94);

    return saturate(powder) * lift;
}

#endif

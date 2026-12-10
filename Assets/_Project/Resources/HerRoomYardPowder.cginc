#ifndef HAPPI_HER_ROOM_YARD_POWDER
#define HAPPI_HER_ROOM_YARD_POWDER

sampler2D _SnowBanks;
float _DrawSnowBanks;

// Coordinates use the same top-left 1152 x 864 map as the yard's collision art.
static const float4 SnowBankBounds[3] = {
    float4(304.0, 316.0, 110.0, 56.0),
    float4(903.0, 670.0, 104.0, 55.0),
    float4(862.0, 371.0, 100.0, 49.0)
};

static const float2 SnowBankCrests[3] = {
    float2(0.35, 0.26), float2(0.30, 0.19), float2(0.19, 0.30)
};

// Bright branches on the same three spruce crowns used by the sway mask.
static const float2 SprucePowderStarts[3] = {
    float2(89.0, 304.0), float2(939.0, 110.0), float2(88.0, 773.0)
};

half3 SnowBankArt(float2 pixel, half3 ground)
{
    [unroll] for (int i = 0; i < 3; i++)
    {
        float4 bounds = SnowBankBounds[i];
        float2 local = (pixel - bounds.xy) / bounds.zw;
        if (all(local >= 0.0) && all(local < 1.0))
        {
            // Samples inside the gutters so filtered edges never pick up the next bank.
            half4 bank = tex2D(_SnowBanks, float2((i + local.x) / 3.0, 1.0 - local.y));
            // Use the nearby snow under the bank to pick up the current art's light and hue.
            half3 light = clamp(ground / half3(0.84, 0.85, 0.94), 0.08, 1.12);
            return lerp(ground, bank.rgb * light, bank.a * 0.95);
        }
    }

    return ground;
}

float LiftedPowder(float2 pixel, float2 source, float reach, float settle, float seed, float gust, float travel)
{
    float2 local = pixel - source;
    // Most pixels are outside a plume. Leave its origin and trajectory in map space.
    UNITY_BRANCH
    if (local.x < -11.0 || local.x > reach + 24.0 || abs(local.y) > 39.0)
        return 0.0;

    float result = 0.0;
    [unroll] for (int i = 0; i < 3; i++)
    {
        float clock = travel * 0.55 + seed + i * 0.356;
        float phase = frac(clock);
        float shape = Hash(float2(floor(clock) + seed * 11.0, i + 19.0));
        float x = reach * phase * (0.77 + 0.23 * shape);
        // The gust lifts powder before it fans out and loses height. Snow shed from
        // branches settles more steeply than the powder skimming over a bank.
        float height = -sin(phase * 3.14159) * (8.0 + shape * 5.0) - 0.13 * x + settle * phase * phase;
        float2 offset = local - float2(x, height);
        float2 radius = float2(8.5 + phase * 24.0, 3.6 + phase * 8.8);
        float2 ellipse = offset / radius;
        float cloud = saturate(1.0 - dot(ellipse, ellipse));

        float2 grains = offset / float2(8.0, 3.4);
        float2 cell = floor(grains);
        float grainSeed = Hash(cell + seed * 43.0 + i * 17.0);
        float2 grain = (frac(grains) - float2(0.5, 0.27 + 0.46 * grainSeed)) * float2(2.1, 4.2);
        float fleck = saturate(1.0 - dot(grain, grain)) * smoothstep(0.50, 0.87, grainSeed);
        float life = smoothstep(0.0, 0.09, phase) * (1.0 - smoothstep(0.36, 1.0, phase));
        result += life * (0.32 * cloud * cloud + 0.88 * fleck * cloud) * (0.65 + shape * 0.35);
    }

    return saturate(result * smoothstep(0.18, 0.79, gust));
}

float YardLiftedPowder(float2 pixel, float gust, float travel)
{
    float amount = 0.0;
    [unroll] for (int i = 0; i < 3; i++)
    {
        if (_DrawSnowBanks > 0.5)
        {
            float4 bounds = SnowBankBounds[i];
            float2 bank = bounds.xy + SnowBankCrests[i] * bounds.zw;
            amount += LiftedPowder(pixel, bank, 92.0, 10.0, 0.127 + i * 0.235, gust, travel);
        }
        amount += LiftedPowder(pixel, SprucePowderStarts[i], 75.0, 24.0, 0.347 + i * 0.241, gust, travel);
    }

    return saturate(amount);
}

#endif

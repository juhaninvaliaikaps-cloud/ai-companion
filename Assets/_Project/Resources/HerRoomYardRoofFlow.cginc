#ifndef HAPPI_HER_ROOM_YARD_ROOF_FLOW
#define HAPPI_HER_ROOM_YARD_ROOF_FLOW

sampler2D _RoofFlow, _RoofPowderDensity;
float _DrawRoofPowder;

float RoofPowderGrains(float2 position, float2 spacing, float spread, float seed)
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

half3 WindblownRoof(half3 paint, float2 mapUv, float2 pixel, float travel, float gust, float sun, float day)
{
    // R covers the snow on both roof slopes, G is weighted distance across
    // the slope, B is the lofted wake and A is its age weighted by coverage.
    half4 roof = tex2D(_RoofFlow, mapUv);
    UNITY_BRANCH
    if (max(roof.r, roof.b) <= 0.004)
        return paint;

    float surface = roof.r;
    float slopeTravel = roof.g / max(0.04, surface);
    float age = roof.a / max(0.04, roof.b);
    float air = roof.b * smoothstep(0.16, 0.84, gust);
    float flow = 0.40 + 0.60 * smoothstep(0.03, 0.87, gust);

    // Advection shares the yard's downwind direction and accumulated wind
    // travel. Two sheets move at different speeds, with wider curl past the eaves.
    float2 upwind = float2(pixel.x - 55.0 * travel, pixel.y - YardDownwind.y * pixel.x);
    half3 eddy = tex2D(_RoofPowderDensity, (upwind + float2(23.0, -17.0)) / float2(520.0, 170.0)).rgb;
    float2 curl = (eddy.bg - 0.5) * float2(34.0, 17.0 + age * 26.0);
    half3 rolling = tex2D(_RoofPowderDensity, (upwind + curl) / float2(425.0, 112.0)).rgb;
    half3 fast = tex2D(_RoofPowderDensity,
        (upwind + 0.57 * curl - float2(18.0 * travel + 73.0, 19.0)) / float2(344.0, 66.0)).rgb;
    float density = smoothstep(0.30, 0.70, rolling.r * 0.58 + fast.g * 0.42);
    float wisps = smoothstep(0.34, 0.75, rolling.g * 0.37 + fast.r * 0.63);
    float gustFront = smoothstep(0.26, 0.69, eddy.r);

    // The thin sheet lies over the painted snow on both slopes. Soft contrast
    // makes it readable over white without tinting the chimney or the roof edge.
    float surfaceSheet = surface * flow * lerp(0.87, 1.0, slopeTravel);
    float powderTone = surfaceSheet * (0.12 + density * 0.64 + wisps * 0.24);
    paint *= 1.0 - powderTone * (0.045 + 0.205 * sun);

    // Beyond the edge the same moving sheet grows looser, then scatters into
    // separate crystals. Lower ambient contrast keeps night powder quiet.
    half3 veil = lerp(half3(0.29, 0.40, 0.59), half3(0.91, 0.954, 1.0), day);
    float liftedVeil = air * (0.13 + density * 0.40 + wisps * 0.31) * (0.65 + 0.35 * gustFront);
    paint = lerp(paint, veil, liftedVeil * (0.052 + 0.62 * sun));

    float nearGrain = RoofPowderGrains(upwind + curl, float2(7.4, 4.1), gust * 0.52 + age * 0.48, 11.6);
    float fastGrain = RoofPowderGrains(upwind - float2(travel * 24.0, 2.1) + curl * 0.53,
        float2(10.3, 5.4), gust * 0.50 + age * 0.48, 65.3);
    float grains = saturate(nearGrain * 0.81 + fastGrain * 0.73);
    float highlights = saturate((surfaceSheet * (0.37 + density * 0.38) + air * (0.48 + wisps * 0.49))
        * grains * (0.10 + 0.86 * sun));
    return lerp(paint, veil, highlights);
}

#endif

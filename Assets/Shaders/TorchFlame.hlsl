// Fixed pixel grid, staggered lifetimes. The hottest overlapping square wins.
float4 TorchFlame(float2 uv, float2 clockSeed, bool held, float fuel)
{
    if (fuel <= 0) return 0;
    float extent = lerp(.35, 1, saturate(fuel));
    float2 p = floor(uv * 18) - float2(9, 2);
    float time = floor(clockSeed.x * 12) / 12;
    float wind = _GrassWind.w * _GrassWindView.x;
    float heat = 0;
    // Overlapping squares follow the slope of the cloth, independent of gusts.
    [unroll] for (int j = 0; j < 4; ++j)
    {
        float pulse = sin(time * 9 + clockSeed.y + j * 2.4);
        float2 baseCorner = held ? float2(-3 + 2 * (j % 2), -2 + 2 * floor(j * .5))
                                 : float2(-5 + 2 * j, -2 + floor(j * .5));
        float width = held ? (j < 2 || pulse > .35 ? 4 : 3) : (pulse > .35 ? 5 : 4);
        width = 1 + round((width - 1) * fuel);
        float2 q = p - round(baseCorner * extent);
        if (all(q >= 0) && all(q < width))
            heat = max(heat, q.y < 1 ? .35 : .64 + .18 * pulse);
    }
    [unroll] for (int i = 0; i < 14; ++i)
    {
        float seed = frac(clockSeed.y + i * .618034);
        float cycle = time * (1.2 + .45 * seed) + i / 14.0 + frac(clockSeed.y);
        float age = frac(cycle);
        float side = frac(seed * 13.17 + floor(cycle) * .38197) * 2 - 1;
        bool spark = i >= 11;
        float size = spark ? 1 : 4 - floor(age * 3.9);
        size = 1 + round((size - 1) * fuel);
        float spread = held ? (spark ? 2.5 : 1.5 - age) : (spark ? 4 : 4 - age * 3);
        float x = side * spread + age * (wind * 3 + sin(time * 7 + seed * 6));
        float y = age * (spark ? 15 : (held ? 13 : 10));
        float2 delta = p - round(float2(x, y) * extent - size * .5);
        if (all(delta >= 0) && all(delta < size))
            heat = max(heat, spark ? .25 : 1 - age * .95);
    }
    if (heat <= .01) return float4(0,0,0,0);
    float3 rgb = heat > .75 ? float3(1, .94, .46) :
        heat > .48 ? float3(1, .64, .08) :
        heat > .2 ? float3(1, .25, .015) : float3(.85, .065, .006);
    return float4(rgb, 1);
}

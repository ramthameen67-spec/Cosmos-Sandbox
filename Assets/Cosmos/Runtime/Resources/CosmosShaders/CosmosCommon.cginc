#ifndef COSMOS_COMMON_INCLUDED
#define COSMOS_COMMON_INCLUDED

#define COSMOS_MAX_STARS 4
#define COSMOS_MAX_OCCLUDERS 8

float4 _CosmosStarPos[COSMOS_MAX_STARS];   // xyz = position (view units), w = radius (view units)
float4 _CosmosStarCol[COSMOS_MAX_STARS];   // rgb = light colour
float4 _StarFlux;                           // per body: flux from stars 0..3 relative to Earth's (set from real distances)
float _CosmosStarCount;
float4 _CosmosOcc[COSMOS_MAX_OCCLUDERS];   // xyz = centre, w = radius (view units): eclipse casters
float _CosmosOccCount;
float4 _CosmosSettings;                    // x = ambient, y = atmosphere visuals (0/1), z = exposure

// Visual exposure compression (NOT physical): Earth = 1, far planets stay visible, close-in planets don't burn out.
float CosmosPick(float4 v, int s)
{
    return dot(v, float4(s == 0, s == 1, s == 2, s == 3));
}

float CosmosStarIntensity(float flux)
{
    return clamp(pow(max(flux, 1e-12), 0.18), 0.30, 1.6);
}

// Fraction of a star's disc visible from P: analytic soft eclipses (umbra, penumbra, annular) by nearby spheres.
float CosmosEclipse(float3 P, float3 selfCentre, float selfRadius, float3 L, float dStar, float starRadius)
{
    float vis = 1.0;
    float angS = asin(saturate(starRadius / max(dStar, 1e-6)));
    int count = (int)_CosmosOccCount;
    for (int i = 0; i < COSMOS_MAX_OCCLUDERS; i++)
    {
        if (i >= count) break;
        float3 c = _CosmosOcc[i].xyz;
        float R = _CosmosOcc[i].w;
        float3 toC = c - P;
        float d = length(toC);
        bool isSelf = distance(c, selfCentre) < selfRadius * 0.5 + 1e-6;
        if (!isSelf && d < dStar && dot(toC, L) > 0.0)
        {
            float angO = asin(saturate(R / max(d, 1e-6)));
            float sep = acos(clamp(dot(toC / max(d, 1e-6), L), -1.0, 1.0));
            float minVis = angO < angS ? 1.0 - (angO * angO) / max(angS * angS, 1e-12) : 0.0;
            vis *= lerp(minVis, 1.0, smoothstep(abs(angO - angS), angO + angS + 1e-6, sep));
        }
    }
    return vis;
}

float CosmosHash(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float CosmosNoise(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(lerp(CosmosHash(i), CosmosHash(i + float3(1, 0, 0)), f.x),
                     lerp(CosmosHash(i + float3(0, 1, 0)), CosmosHash(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(CosmosHash(i + float3(0, 0, 1)), CosmosHash(i + float3(1, 0, 1)), f.x),
                     lerp(CosmosHash(i + float3(0, 1, 1)), CosmosHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
}
#endif

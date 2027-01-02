#ifndef SPACE_JUNKYARD_CLAY_LIGHTING
#define SPACE_JUNKYARD_CLAY_LIGHTING
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "ClayLight.hlsl"

TEXTURE2D(_Impressions);
SAMPLER(sampler_Impressions);

// A soft light from high above, only while the camera of the yard draws (YardShipLight), and the way to it. Otherwise 0.
half4 _ClayAbove;
half4 _ClayAboveWay;

// In object space, where slopes stay on the dough as modules move, without UV seams. Not normalized.
half3 PressedSlope(float3 p, half3 n, half amount, out half height)
{
    half3 w = n * n;
    w *= w;
    w /= max(0.001h, w.x + w.y + w.z);
    half3 x = SAMPLE_TEXTURE2D(_Impressions, sampler_Impressions, p.zy).rgb - 0.5h;
    half3 y = SAMPLE_TEXTURE2D(_Impressions, sampler_Impressions, p.xz).rgb - 0.5h;
    half3 z = SAMPLE_TEXTURE2D(_Impressions, sampler_Impressions, p.xy).rgb - 0.5h;
    height = dot(w, half3(x.b, y.b, z.b));
    half3 slope = w.x * half3(0, x.g, x.r) + w.y * half3(y.r, 0, y.g) + w.z * half3(z.r, z.g, 0);
    return n - amount * (slope - n * dot(slope, n));
}

half3 PressedNormal(float3 p, half3 n, half amount, out half height)
{
    return TransformObjectToWorldNormal(PressedSlope(p, n, amount, height));
}

// GGX with Smith visibility.
float Glint(float3 n, float3 v, float3 l, float roughness)
{
    float3 h = SafeNormalize(v + l);
    float nl = saturate(dot(n, l));
    float nv = saturate(dot(n, v));
    float nh = saturate(dot(n, h));
    float a = roughness * roughness;
    float d = nh * nh * (a * a - 1) + 1;
    float visibility = 0.5 / max(0.001, lerp(2 * nl * nv, nl + nv, a));
    float fresnel = 0.035 + 0.965 * pow(1 - saturate(dot(v, h)), 5);
    return nl * a * a * fresnel * visibility / max(0.00001, PI * d * d);
}

// Relief is how much of the hollows and prints shows, 1 for all of it.
half4 ShadeClay(float3 positionOS, half3 normalOS, float3 positionWS, float2 pixel,
    half4 pigment, half2 finish, half4 solar, half relief)
{
    half clay = smoothstep(0.25h, 0.54h, finish.x);
    half height;
    half3 n = PressedNormal(positionOS * _Scale, normalize(normalOS), _Grain * clay * relief, height);
    float3 v = GetWorldSpaceNormalizeViewDir(positionWS);
    Light sun = GetMainLight();
    // A negative exposure keeps the workshop's studio lighting.
    bool orbital = solar.w >= 0;
    if (orbital)
    {
        sun.direction = solar.xyz;
        sun.color *= solar.w;
    }
    else
    {
        sun.shadowAttenuation = MainLightRealtimeShadow(TransformWorldToShadowCoord(positionWS));
    }
    half nl = dot(n, sun.direction);
    half nv = saturate(dot(n, v));
    half roughness = lerp(0.32h, _Roughness, clay);
    half3 albedo = pigment.rgb * (1 + height * clay * relief * 0.52h);
    half ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(pixel)).indirectAmbientOcclusion;
    ao *= ao * lerp(0.14h, 1, pigment.a);
    half3 key = sun.color * sun.distanceAttenuation * lerp(0.24h, 1, sun.shadowAttenuation);
    half wrap = _Wrap * clay;
    half diffuse = saturate((nl + wrap) / (1 + wrap));
    half3 scatter = half3(1, .32, .12) * clay * saturate(1 - abs(nl) * 2) * wrap;
    half3 fill = ClayFill * (0.32h + 0.56h * saturate(n.y * .5h + .5h));
    half3 rimDir = normalize(half3(.66, .68, .68));
    half3 rim = ClayRim;
    half3 reflection = ClayFill;
    if (orbital)
    {
        // The studio's fixed backlight otherwise paints a bright rim across the night side.
        half day = solar.w * smoothstep(-.22h, .4h, nl);
        fill *= lerp(half3(.12h, .17h, .32h), half3(.7h, .78h, .9h), day);
        rimDir = sun.direction;
        rim *= solar.w;
        reflection *= .1h + .9h * day;
    }
    else
    {
        // It goes into the clay as the key's does, with the same warm edge where it fades.
        half above = dot(n, _ClayAboveWay.xyz);
        fill += _ClayAbove.rgb * (INV_PI * (saturate((above + wrap) / (1 + wrap)) +
            half3(1, .32, .12) * (clay * saturate(1 - abs(above) * 2) * wrap)));
    }
    half edge = (1 - nv) * saturate(dot(n, rimDir));
    half3 color = albedo * (fill + (diffuse + scatter) * key * INV_PI);
    color += Glint(n, v, sun.direction, roughness) * key;
    color += rim * (albedo + .38h) * edge * edge * 4.5h;
    color += reflection * (1 - clay) * (pow(1 - nv, 3) + .36h * pow(saturate(-n.z), 26));
    color *= ao;
    color += finish.y * albedo;
    return half4(color, 1);
}
#endif

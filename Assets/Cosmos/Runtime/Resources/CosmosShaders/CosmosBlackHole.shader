// Schwarzschild black hole with a lensed accretion disk, ray traced per pixel (units: Schwarzschild radius = 1).
// Null geodesics: d2x/dl2 = -(3/2) h^2 x / r^5, where h = |x × v|. The disk itself is visual (no gas physics).
Shader "Cosmos/BlackHole"
{
    Properties { _ZTest ("ZTest", Float) = 4 }
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Front
            ZTest [_ZTest]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "CosmosCommon.cginc"

            sampler2D _CosmosSky;
            float _CosmosSkyIntensity;
            float4 _DiskNormal;
            float _Rs, _Steps, _DiskTime;

            #define R_IN 2.6
            #define R_OUT 13.0
            #define R_B 25.0

            struct v2f { float4 pos : SV_POSITION; float3 wP : TEXCOORD0; };

            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wP = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float3 centre = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
                float rs = max(_Rs, 1e-6);
                float3 cam = (_WorldSpaceCameraPos - centre) / rs;
                float3 far = (i.wP - centre) / rs;
                float3 dir = normalize(i.wP - _WorldSpaceCameraPos);
                float3 n = normalize(_DiskNormal.xyz);
                float3 t1 = normalize(cross(n, float3(0, 0, 1)) + float3(1e-4, 0, 0));
                float3 t2 = cross(n, t1);

                float3 p = dot(cam, cam) > R_B * R_B ? far - dir * (2.0 * dot(far, dir)) : cam;
                float3 vel = dir;
                float3 hv = cross(p, vel);
                float h2 = dot(hv, hv);
                float impact = sqrt(h2);
                float3 col = 0.0;
                float alpha = 0.0;
                float captured = 0.0;
                float prev = dot(p, n);
                int steps = (int)_Steps;

                [loop]
                for (int k = 0; k < 200; k++)
                {
                    if (k >= steps) break;
                    float r2 = dot(p, p);
                    float r = sqrt(r2);
                    if (r < 1.0) { captured = 1.0; break; }
                    if (r > R_B * 1.05 && dot(p, vel) > 0.0) break;
                    float dt = clamp(0.11 * r, 0.035, 1.6);
                    vel -= (1.5 * h2 / (r2 * r2 * r)) * p * dt;
                    float3 pn = p + vel * dt;
                    float side = dot(pn, n);
                    if (side * prev < 0.0)
                    {
                        float3 q = lerp(p, pn, prev / (prev - side));
                        float rq = length(q);
                        if (rq > R_IN && rq < R_OUT)
                        {
                            float ang = atan2(dot(q, t2), dot(q, t1)) - _DiskTime * 6.0 / pow(rq, 1.5);   // Keplerian shear
                            float2 cs = float2(cos(ang), sin(ang));
                            float n1 = CosmosNoise(float3(rq * 2.2, cs * 3.0));
                            float n2 = CosmosNoise(float3(rq * 7.0, cs * 6.0));
                            float rings = 0.68 + 0.64 * CosmosNoise(float3(rq * 12.0, cs * 0.8));   // fine concentric bands
                            float streak = (0.35 + n1 * n1 + 0.55 * n2) * rings;
                            float profile = smoothstep(R_IN, R_IN + 0.7, rq) * (1.0 - smoothstep(R_OUT - 5.0, R_OUT, rq)) * pow(R_IN / rq, 1.7);
                            float beta = sqrt(0.5 / max(rq - 1.0, 0.2));                     // circular-orbit speed
                            float3 orbit = normalize(cross(n, q));
                            float cosv = -dot(orbit, vel) / max(length(vel), 1e-6);
                            float doppler = sqrt(saturate(1.0 - beta * beta)) / (1.0 - beta * cosv);
                            float inten = profile * streak * doppler * doppler * sqrt(saturate(1.0 - 1.0 / rq)) * 3.4;
                            float heat = clamp(pow(R_IN / rq, 0.9) * doppler, 0.0, 1.4);
                            float3 ec = heat > 0.55 ? lerp(float3(1.0, 0.66, 0.36), float3(1.0, 0.95, 0.86), saturate((heat - 0.55) / 0.45))
                                                    : lerp(float3(0.70, 0.30, 0.12), float3(1.0, 0.66, 0.36), saturate(heat / 0.55));
                            col += (1.0 - alpha) * ec * inten;
                            alpha += (1.0 - alpha) * min(inten * 0.9, 0.94);
                        }
                    }
                    prev = side;
                    p = pn;
                }

                if (captured > 0.5) alpha = 1.0;
                else
                {
                    // gravitationally lensed background: Milky Way plus stars, fading out where deflection is small
                    float3 d = normalize(vel);
                    float2 uv = float2(atan2(d.z, d.x) / 6.2831853, 0.5 - asin(clamp(d.y, -1.0, 1.0)) / 3.1415927);
                    float3 sky = tex2Dlod(_CosmosSky, float4(uv, 0, 0)).rgb * _CosmosSkyIntensity;
                    float3 cell = floor(d * 260.0);
                    sky += step(0.9965, CosmosHash(cell)) * CosmosHash(cell + 7.0) * float3(0.9, 0.92, 1.0);
                    float w = 1.0 - smoothstep(6.0, R_B * 0.55, impact);
                    col += (1.0 - alpha) * sky * w;
                    alpha += (1.0 - alpha) * w;
                }
                return float4(1.0 - exp(-col * 1.35), alpha);
            }
            ENDCG
        }
    }
    Fallback Off
}

Shader "Cosmos/Planet"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "gray" {}
        _DataTex ("Height, Ocean, Lights, Clouds", 2D) = "black" {}
        _CloudTex ("Cloud override", 2D) = "black" {}
        _NightTex ("Night override", 2D) = "black" {}
        _RingTex ("Ring profile", 2D) = "black" {}
        _Tint ("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "CosmosCommon.cginc"

            sampler2D _MainTex, _DataTex, _CloudTex, _NightTex, _RingTex;
            float4 _Tint, _BetaR, _RingNormal;
            float _UseCloudTex, _UseNightTex, _HeuristicSpec, _FlipAlbedo, _AtmoStrength, _CloudShift, _CloudStrength;
            float _Specular, _NightLights, _Emissive, _BumpScale, _DetailAmount, _RingInner, _RingOuter, _RingOpacity, _PlanetRadius;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 wN : TEXCOORD1;
                float3 wP : TEXCOORD2;
                float3 oP : TEXCOORD3;
            };

            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.wN = UnityObjectToWorldNormal(v.normal);
                o.wP = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.oP = v.vertex.xyz;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float3 N0 = normalize(i.wN);
                float3 V = normalize(_WorldSpaceCameraPos - i.wP);
                float3 centre = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
                float3 op = normalize(i.oP);
                float2 uv = i.uv;
                // real-world maps have north at the top (v = 1), generated maps at v = 0
                float2 auv = float2(uv.x, lerp(uv.y, 1.0 - uv.y, _FlipAlbedo));
                float3 albedo = tex2D(_MainTex, auv).rgb * _Tint.rgb;
                float4 data = tex2D(_DataTex, uv);
                float2 cuv = uv + float2(_CloudShift, 0);
                float cloud = lerp(tex2D(_DataTex, cuv).a, tex2D(_CloudTex, float2(cuv.x, 1.0 - cuv.y)).r, _UseCloudTex) * _CloudStrength;
                float ocean = lerp(data.g, saturate((albedo.b - albedo.r * 1.5) * 8.0), _HeuristicSpec);

                // close-up detail so terrain does not turn blurry when you fly near it
                float detail = CosmosNoise(op * 150.0) * 0.55 + CosmosNoise(op * 480.0) * 0.30 + CosmosNoise(op * 1500.0) * 0.15 - 0.5;
                albedo *= 1.0 + detail * 0.40 * _DetailAmount * (1.0 - ocean);
                float height = data.r + detail * 0.05 * _DetailAmount * (1.0 - ocean);
                height *= 1.0 - cloud * 0.8;

                // relief from the height map using screen-space derivatives (Mikkelsen, no tangents needed)
                float3 dpdx = ddx(i.wP), dpdy = ddy(i.wP);
                float dhdx = ddx(height), dhdy = ddy(height);
                float3 r1 = cross(dpdy, N0), r2 = cross(N0, dpdx);
                float dt = dot(dpdx, r1);
                float3 grad = sign(dt) * (dhdx * r1 + dhdy * r2) * _BumpScale;
                float3 N = normalize(abs(dt) * N0 - grad + N0 * 1e-12);

                // tangent frame in object space (for cloud shadows)
                float3 east = normalize(cross(op, float3(0, 1, 0)) + float3(1e-5, 0, 0));
                float3 north = cross(east, op);

                float3 baseC = lerp(albedo, float3(0.87, 0.89, 0.93), cloud);
                float airless = 1.0 - saturate(_AtmoStrength * 4.0);
                float mu = saturate(dot(N0, V));
                float3 col = baseC * _CosmosSettings.x;
                float day = 0.0;
                int stars = (int)_CosmosStarCount;
                for (int s = 0; s < COSMOS_MAX_STARS; s++)
                {
                    if (s >= stars) break;
                    float3 toS = _CosmosStarPos[s].xyz - i.wP;
                    float d = length(toS);
                    float3 L = toS / max(d, 1e-6);
                    float inten = CosmosStarIntensity(CosmosPick(_StarFlux, s)) * _CosmosSettings.z;
                    float ndlg = dot(N0, L);
                    float ndl = dot(N, L);
                    float vis = CosmosEclipse(i.wP, centre, _PlanetRadius, L, d, _CosmosStarPos[s].w);

                    if (_RingOpacity > 0.001)   // shadow of the rings on the planet
                    {
                        float denom = dot(L, _RingNormal.xyz);
                        if (abs(denom) > 1e-5)
                        {
                            float t = dot(centre - i.wP, _RingNormal.xyz) / denom;
                            if (t > 0.0)
                            {
                                float rr = length(i.wP + L * t - centre) / max(_PlanetRadius, 1e-6);
                                float ru = (rr - _RingInner) / max(_RingOuter - _RingInner, 1e-4);
                                if (ru > 0.0 && ru < 1.0) vis *= 1.0 - tex2Dlod(_RingTex, float4(ru, 0.5, 0, 0)).a * _RingOpacity * 0.85;
                            }
                        }
                    }

                    float w = 0.10 * _AtmoStrength;
                    float lambert = saturate((lerp(ndl, ndlg, cloud) + w) / (1.0 + w));
                    float mu0 = saturate(ndl);
                    float lommel = min(2.0 * mu0 / (mu0 + mu + 1e-3), 1.25);
                    float diff = lerp(lambert, lommel * 0.7 + lambert * 0.3, airless) * smoothstep(-0.08 - w, 0.04, ndlg);

                    // sunlight reddens near the terminator after travelling through the atmosphere
                    float3 trans = exp(-_BetaR.rgb * 0.012 * _AtmoStrength * 0.6 / max(ndlg + 0.12, 0.05));
                    float3 sunCol = _CosmosStarCol[s].rgb * trans * inten * vis;

                    // cloud shadows on the ground, offset towards the sun
                    float3 Lo = normalize(mul((float3x3)unity_WorldToObject, L));
                    float2 sunShift = float2(dot(Lo, east) / max(sqrt(saturate(1.0 - op.y * op.y)), 0.15) * 0.0012, -dot(Lo, north) * 0.0024);
                    float shadowCloud = lerp(tex2Dlod(_DataTex, float4(cuv + sunShift, 0, 0)).a, tex2Dlod(_CloudTex, float4(cuv.x + sunShift.x, 1.0 - (cuv.y + sunShift.y), 0, 0)).r, _UseCloudTex) * _CloudStrength;
                    float surfaceShadow = 1.0 - 0.55 * shadowCloud * (1.0 - cloud);

                    col += baseC * sunCol * diff * surfaceShadow;

                    // ocean sun glint (Fresnel)
                    float3 H = normalize(L + V);
                    float fres = 0.02 + 0.98 * pow(1.0 - saturate(dot(V, H)), 5.0);
                    float nh = saturate(dot(N0, H));
                    float spec = (pow(nh, 220.0) * 60.0 + pow(nh, 24.0) * 1.5) * fres;
                    col += sunCol * spec * ocean * _Specular * (1.0 - cloud) * saturate(ndlg * 4.0);

                    day = max(day, saturate(ndlg * 5.0 + 0.05));
                }

                float3 lit = 1.0 - exp(-col * 1.15);     // gentle highlight roll-off

                float lum = dot(albedo, float3(0.2126, 0.7152, 0.0722));
                float3 emission = albedo * _Emissive * saturate((lum - 0.12) * 4.0) * 1.6;
                float3 lights = lerp(data.b * float3(1.0, 0.72, 0.38), tex2D(_NightTex, float2(uv.x, 1.0 - uv.y)).rgb, _UseNightTex);
                emission += lights * _NightLights * (1.0 - day) * (1.0 - cloud * 0.85) * 1.7;
                return float4(lit + emission, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}

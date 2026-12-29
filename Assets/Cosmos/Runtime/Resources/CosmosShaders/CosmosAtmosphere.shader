// Single-scattering atmosphere (Rayleigh + Mie) ray-marched through a shell, in planet-radius units.
Shader "Cosmos/Atmosphere"
{
    Properties
    {
        _Cull ("Cull", Float) = 2
        _ZTest ("ZTest", Float) = 4
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull [_Cull]
            ZTest [_ZTest]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "CosmosCommon.cginc"

            float4 _BetaR;
            float _Mie, _Strength, _ShellRatio, _PlanetRadius;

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
                float R = max(_PlanetRadius, 1e-6);
                float3 pos = (i.wP - centre) / R;
                float3 cam = (_WorldSpaceCameraPos - centre) / R;
                float3 rd = normalize(pos - cam);
                float3 ro;
                float tmax;
                if (dot(cam, cam) > _ShellRatio * _ShellRatio) { ro = pos; tmax = max(-2.0 * dot(ro, rd), 0.0); }   // numerically stable far away
                else { ro = cam; tmax = length(pos - cam); }
                float b = dot(ro, rd);
                float disc = b * b - (dot(ro, ro) - 1.0);
                if (disc > 0.0)
                {
                    float tp = -b - sqrt(disc);
                    if (tp > 0.0) tmax = min(tmax, tp);
                }

                const float H = 0.012;
                const int STEPS = 10;
                float ds = tmax / STEPS;
                float3 sum = 0.0;
                float odv = 0.0;
                int stars = (int)_CosmosStarCount;
                for (int k = 0; k < STEPS; k++)
                {
                    float3 p = ro + rd * ((k + 0.5) * ds);
                    float r = length(p);
                    float h = max(r - 1.0, 0.0);
                    float dens = exp(-h / H) * ds;
                    odv += dens;
                    float horizon = -sqrt(saturate(1.0 - 1.0 / max(r * r, 1e-6)));
                    for (int s = 0; s < COSMOS_MAX_STARS; s++)
                    {
                        if (s >= stars) break;
                        float3 toS = _CosmosStarPos[s].xyz - (centre + p * R);
                        float d = length(toS);
                        float3 L = toS / max(d, 1e-6);
                        float mu = dot(p, L) / max(r, 1e-6);
                        float lit = smoothstep(horizon - 0.04, horizon + 0.08, mu);
                        float odl = H * exp(-h / H) * 0.6 / max(mu - horizon + 0.04, 0.06);
                        float3 attn = exp(-(_BetaR.rgb + _Mie) * (odv + odl));
                        float c = dot(rd, L);
                        float phaseR = 0.75 * (1.0 + c * c);
                        float g = 0.76;
                        float phaseM = (1.0 - g * g) / pow(abs(1.0 + g * g - 2.0 * g * c), 1.5) * 0.12;
                        float inten = CosmosStarIntensity(CosmosPick(_StarFlux, s)) * _CosmosSettings.z;
                        sum += dens * attn * lit * inten * _CosmosStarCol[s].rgb * (_BetaR.rgb * phaseR + _Mie * phaseM);
                    }
                }
                float3 col = sum * _Strength * _CosmosSettings.y;
                return float4(1.0 - exp(-col * 1.15), 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}

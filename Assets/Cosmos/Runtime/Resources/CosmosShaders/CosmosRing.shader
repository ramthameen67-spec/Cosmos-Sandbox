Shader "Cosmos/Ring"
{
    Properties { _MainTex ("Radial profile", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "CosmosCommon.cginc"

            sampler2D _MainTex;
            float _PlanetRadius, _Opacity;

            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 wP : TEXCOORD1; float3 wN : TEXCOORD2; };

            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.wP = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.wN = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float4 t = tex2D(_MainTex, float2(i.uv.x, 0.5));
                float3 centre = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
                float3 N = normalize(i.wN);
                float3 V = normalize(_WorldSpaceCameraPos - i.wP);
                float3 col = t.rgb * _CosmosSettings.x * 2.0;
                int stars = (int)_CosmosStarCount;
                for (int s = 0; s < COSMOS_MAX_STARS; s++)
                {
                    if (s >= stars) break;
                    float3 toS = _CosmosStarPos[s].xyz - i.wP;
                    float d = length(toS);
                    float3 L = toS / max(d, 1e-6);
                    float inten = CosmosStarIntensity(CosmosPick(_StarFlux, s)) * _CosmosSettings.z;
                    float muL = abs(dot(N, L));
                    float light = dot(N, L) * dot(N, V) > 0.0 ? (0.35 + 0.65 * sqrt(muL)) : (0.10 + 0.30 * (1.0 - t.a));
                    light += pow(saturate(dot(-V, L)), 12.0) * 0.6 * (1.0 - t.a * 0.5);       // forward scattering
                    float3 p = (i.wP - centre) / max(_PlanetRadius, 1e-6);                  // planet shadow on the rings
                    float b = dot(p, L);
                    float shadow = b < 0.0 ? smoothstep(-0.02, 0.02, b * b - (dot(p, p) - 1.0)) : 0.0;
                    float vis = CosmosEclipse(i.wP, centre, _PlanetRadius, L, d, _CosmosStarPos[s].w);
                    col += t.rgb * _CosmosStarCol[s].rgb * inten * light * (1.0 - shadow) * vis * 0.8;
                }
                return float4(1.0 - exp(-col * 1.15), t.a * _Opacity);
            }
            ENDCG
        }
    }
    Fallback Off
}

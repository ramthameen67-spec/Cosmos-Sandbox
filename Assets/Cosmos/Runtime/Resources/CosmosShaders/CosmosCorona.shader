// Animated corona, streamers and limb prominences on an additive billboard around a star (visual only).
Shader "Cosmos/Corona"
{
    Properties
    {
        _Color ("Colour", Color) = (1,0.7,0.35,1)
        _Radius ("Star radius in half-quad units", Float) = 0.28
        _Seed ("Seed", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "CosmosCommon.cginc"

            float4 _Color;
            float _Radius, _Seed;

            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float2 p = i.uv * 2.0 - 1.0;                    // -1..1 across the billboard
                float len = length(p);
                float r = len / max(_Radius, 1e-4);             // distance in star radii
                float2 d = p / max(len, 1e-5);
                float h = max(r - 1.0, 0.0);
                float t = _Time.y;

                float3 deep = pow(saturate(_Color.rgb), 3.2);     // a richer version of the star's own colour

                // streamers: noise around the limb that drifts outwards
                float n1 = CosmosNoise(float3(d * 3.0, h * 1.3 - t * 0.09) + _Seed);
                float n2 = CosmosNoise(float3(d * 9.0, h * 3.6 - t * 0.22) + _Seed * 1.7);
                float streak = 0.25 + 1.5 * n1 * n1 + 0.5 * n2;
                float inner = exp(-h / 0.055);
                float mid = exp(-h / 0.30) * 0.5 * streak;
                float outer = exp(-h / 1.15) * 0.14 * (0.5 + n1);

                // prominences: loops whose height rises and falls around the limb, broken up by turbulence
                float lift = 1.0 + 0.14 * CosmosNoise(float3(d * 4.5, t * 0.06) + _Seed * 2.3);
                float arcs = exp(-(r - lift) * (r - lift) / 0.0012) + 0.55 * exp(-(r - 1.025) * (r - 1.025) / 0.0025);
                float active = smoothstep(0.36, 0.66, CosmosNoise(float3(d * 3.0, t * 0.03) + _Seed * 3.1));
                float wisp = 0.4 + 1.2 * CosmosNoise(float3(d * 22.0, r * 18.0 - t * 0.5) + _Seed);
                float prom = arcs * active * wisp;

                float fade = saturate((1.0 - len) * 2.5);       // never show the quad's edge
                float outside = smoothstep(0.9, 1.0, r) * fade;
                float3 limbColour = lerp(deep, float3(1.0, 0.76, 0.45), saturate(inner) * 0.65);
                float3 col = limbColour * (inner * 0.9) * outside
                           + deep * (mid * 1.1 + outer) * outside
                           + lerp(deep, _Color.rgb, 0.35) * prom * 1.3 * outside;
                return float4(col * _Color.a, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}

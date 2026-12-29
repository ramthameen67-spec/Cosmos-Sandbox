Shader "Cosmos/Star"
{
    Properties
    {
        _MainTex ("Granulation", 2D) = "white" {}
        _Tint ("Tint", Color) = (1,1,1,1)
        _Intensity ("Intensity", Float) = 1.8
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

            sampler2D _MainTex;
            float4 _Tint;
            float _Intensity;

            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 wN : TEXCOORD1; float3 wP : TEXCOORD2; float3 oP : TEXCOORD3; };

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
                float mu = saturate(dot(normalize(i.wN), normalize(_WorldSpaceCameraPos - i.wP)));
                float t = _Time.y;
                float3 a = tex2D(_MainTex, i.uv + float2(t * 0.0012, 0)).rgb;
                float3 b = tex2D(_MainTex, i.uv + float2(-t * 0.0009, 0)).rgb;
                float3 op = normalize(i.oP);
                float gran = CosmosNoise(op * 90.0 + float3(t * 0.15, 0, 0)) * 0.6 + CosmosNoise(op * 260.0 - float3(0, t * 0.25, 0)) * 0.4;
                float cells = CosmosNoise(op * 28.0 + float3(0, t * 0.05, 0));
                float3 col = lerp(a, b, 0.5) * (0.45 + 0.75 * gran + 0.35 * cells);
                col *= col * 1.05;                       // deepen the star's own hue so granules stand out (visual)
                // bright active regions that slowly boil (visual only)
                float hot = smoothstep(0.60, 0.84, CosmosNoise(op * 9.0 + float3(0, 0, t * 0.04)) * 0.6 + CosmosNoise(op * 31.0) * 0.4);
                col += hot * _Tint.rgb * float3(0.75, 0.55, 0.30);
                float3 limb = saturate(1.0 - float3(0.40, 0.55, 0.72) * (1.0 - mu));   // limb darkening, redder at the edge
                return float4(col * limb * _Intensity * _Tint.rgb, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}

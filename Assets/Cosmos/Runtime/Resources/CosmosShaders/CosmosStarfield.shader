Shader "Cosmos/Starfield"
{
    Properties { _Intensity ("Intensity", Float) = 1.5 }
    SubShader
    {
        Tags { "Queue"="Background+10" "RenderType"="Background" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _Intensity;
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float2 d = i.uv * 2.0 - 1.0;
                float a = saturate(1.0 - dot(d, d));
                return float4(i.color.rgb * i.color.a * a * a * _Intensity, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}

Shader "Custom/ScrollingMist2D"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _MistColor ("Mist Color", Color) = (0.58, 0.66, 0.85, 0.30)
        _Scale ("Noise Scale", Range(0.5, 12.0)) = 3.2
        _Speed1 ("Layer 1 Speed (XY)", Vector) = (0.14, 0.02, 0, 0)
        _Speed2 ("Layer 2 Speed (XY)", Vector) = (-0.09, 0.03, 0, 0)
        _Density ("Mist Density", Range(0.2, 2.5)) = 1.15
        _EdgeFadeX ("Side Softness", Range(0.02, 0.4)) = 0.14
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+15"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata_t
            {
                float4 vertex : POSITION;
                float2 texcoord : TEXCOORD0;
                float4 color : COLOR;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 worldPos : TEXCOORD1;
                float4 color : COLOR;
            };

            fixed4 _MistColor;
            float _Scale;
            float4 _Speed1;
            float4 _Speed2;
            float _Density;
            float _EdgeFadeX;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.uv = IN.texcoord;
                OUT.worldPos = mul(unity_ObjectToWorld, IN.vertex).xyz;
                OUT.color = IN.color;
                return OUT;
            }

            float hash(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.12);
                return frac(p.x * p.y);
            }

            float valueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float a = hash(i);
                float b = hash(i + float2(1.0, 0.0));
                float c = hash(i + float2(0.0, 1.0));
                float d = hash(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float fbm(float2 p)
            {
                float v = 0.0;
                v += 0.55 * valueNoise(p);
                v += 0.30 * valueNoise(p * 2.07 + float2(5.2, 1.3));
                v += 0.15 * valueNoise(p * 4.13 + float2(1.7, 9.2));
                return v;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                float2 wp = IN.worldPos.xy * (_Scale * 0.12);
                float n1 = fbm(wp + _Time.y * _Speed1.xy);
                float n2 = fbm(wp * 1.45 + _Time.y * _Speed2.xy + float2(3.7, 2.1));
                float mist = smoothstep(0.28, 0.82, (n1 * 0.6 + n2 * 0.4) * _Density);

                // Płynne zanikanie na brzegach poziomych i ku górze (gęstsza mgła przy ziemi).
                float fadeX = smoothstep(0.0, _EdgeFadeX, IN.uv.x) * smoothstep(0.0, _EdgeFadeX, 1.0 - IN.uv.x);
                float fadeBottom = smoothstep(0.0, 0.18, IN.uv.y);
                float fadeTop = smoothstep(1.0, 0.25, IN.uv.y);

                fixed4 col = _MistColor * IN.color;
                col.a *= mist * fadeX * fadeBottom * fadeTop;
                return col;
            }
            ENDCG
        }
    }
}

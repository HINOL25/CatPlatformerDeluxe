Shader "Custom/SoftDarknessMask2D"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _MaskColor ("Darkness Color", Color) = (0.03, 0.04, 0.09, 0.88)
        _RectSize ("World Size (W, H)", Vector) = (20, 12, 0, 0)
        _EdgeSoftness ("Edge Softness (L, R, B, T)", Vector) = (3.0, 3.0, 2.5, 2.5)
        _LightCarveStrength ("Light Hole Strength", Range(0.0, 1.5)) = 1.05
        _NoiseStrength ("Subtle Shadow Grain", Range(0.0, 0.15)) = 0.03
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+50"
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

            fixed4 _MaskColor;
            float4 _RectSize;
            float4 _EdgeSoftness;
            float _LightCarveStrength;
            float _NoiseStrength;

            // Globalne tablice aktywnych świateł 2D (aktualizowane raz na klatkę przez DarknessMaskZone2D).
            // xy = pozycja świata, z = promień światła, w = siła (0..1.5)
            float4 _DarkMaskLights[32];
            int _DarkMaskLightCount;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.uv = IN.texcoord;
                OUT.worldPos = mul(unity_ObjectToWorld, IN.vertex).xyz;
                OUT.color = IN.color;
                return OUT;
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                // Miękkie, płynne krawędzie maski w jednostkach świata (lewa, prawa, dół, góra).
                float w = max(0.01, _RectSize.x);
                float h = max(0.01, _RectSize.y);

                float distL = IN.uv.x * w;
                float distR = (1.0 - IN.uv.x) * w;
                float distB = IN.uv.y * h;
                float distT = (1.0 - IN.uv.y) * h;

                float fadeL = _EdgeSoftness.x > 0.001 ? smoothstep(0.0, _EdgeSoftness.x, distL) : 1.0;
                float fadeR = _EdgeSoftness.y > 0.001 ? smoothstep(0.0, _EdgeSoftness.y, distR) : 1.0;
                float fadeB = _EdgeSoftness.z > 0.001 ? smoothstep(0.0, _EdgeSoftness.z, distB) : 1.0;
                float fadeT = _EdgeSoftness.w > 0.001 ? smoothstep(0.0, _EdgeSoftness.w, distT) : 1.0;

                float edgeMask = fadeL * fadeR * fadeB * fadeT;

                // Dynamiczne wycinanie miękkich kręgów światła przez wszystkie aktywne Point Light 2D!
                float totalLight = 0.0;
                int count = min(_DarkMaskLightCount, 32);
                for (int i = 0; i < count; i++)
                {
                    float4 ld = _DarkMaskLights[i];
                    float radius = max(0.05, ld.z);
                    float d = distance(IN.worldPos.xy, ld.xy);
                    if (d < radius)
                    {
                        float atten = 1.0 - smoothstep(radius * 0.18, radius, d);
                        totalLight += atten * ld.w;
                    }
                }

                float lightCut = saturate(totalLight * _LightCarveStrength);
                float grain = (hash21(floor(IN.worldPos.xy * 18.0) + floor(_Time.y * 2.0)) - 0.5) * _NoiseStrength;

                fixed4 col = _MaskColor * IN.color;
                col.a = saturate(col.a * edgeMask * (1.0 - lightCut) + grain * edgeMask);
                return col;
            }
            ENDCG
        }
    }
}

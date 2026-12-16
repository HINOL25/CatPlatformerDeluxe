Shader "Custom/DynamicVisibility2D"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _DepthTex ("Polar Raycast Depth Map (Nx2 RG16)", 2D) = "white" {}
        _OcclusionColor ("Out-Of-Sight Dim Color", Color) = (0.015, 0.02, 0.05, 0.54)
        _RayCount ("Ray Count", Float) = 256.0
        _MaxVisionRange ("Max Vision Range", Float) = 28.0
        _WallPeekMargin ("Wall Surface Keep-Lit Margin", Range(0.0, 3.0)) = 0.95
        _EdgeSoftness ("Shadow Edge Softness", Range(0.1, 5.0)) = 1.65
        _PenumbraBins ("Angular Penumbra Softness (Bins)", Range(0.0, 6.0)) = 1.8
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+55"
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

            sampler2D _DepthTex;
            fixed4 _OcclusionColor;
            float _RayCount;
            float _MaxVisionRange;
            float _WallPeekMargin;
            float _EdgeSoftness;
            float _PenumbraBins;

            // xy = pozycja oczu gracza w świecie, z = aktywny zasięg wzroku, w = czy aktywny (1/0)
            float4 _Player1Data;
            float4 _Player2Data;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.uv = IN.texcoord;
                OUT.worldPos = mul(unity_ObjectToWorld, IN.vertex).xyz;
                OUT.color = IN.color;
                return OUT;
            }

            // Odczytuje 16-bitowo zakodowany (w kanałach R i G) dystans promienia z ręczną interpolacją cykliczną (bez szwu 0/360°!).
            float SamplePolarDist(float binPos, float rowV)
            {
                float N = max(16.0, _RayCount);
                float wrapped = binPos - floor(binPos / N) * N;
                float i0 = floor(wrapped);
                float f = wrapped - i0;
                float i1 = fmod(i0 + 1.0, N);

                float u0 = (i0 + 0.5) / N;
                float u1 = (i1 + 0.5) / N;

                fixed4 c0 = tex2D(_DepthTex, float2(u0, rowV));
                fixed4 c1 = tex2D(_DepthTex, float2(u1, rowV));

                float d0 = (c0.r * 255.0 * 256.0 + c0.g * 255.0) / 65535.0;
                float d1 = (c1.r * 255.0 * 256.0 + c1.g * 255.0) / 65535.0;

                return lerp(d0, d1, f) * _MaxVisionRange;
            }

            // Oblicza widoczność (0 = zasłonięte za ścianą, 1 = w bezpośrednim polu widzenia) dla jednego gracza.
            float ComputePlayerVisibility(float2 worldPos, float4 pData, float rowV)
            {
                if (pData.w < 0.5 || pData.z <= 0.01)
                {
                    return 0.0;
                }

                float2 delta = worldPos - pData.xy;
                float dist = length(delta);
                float activeRange = pData.z;

                // Najbliższe otoczenie gracza zawsze w 100% jasne.
                if (dist < 0.75)
                {
                    return 1.0;
                }

                float rangeFade = 1.0 - smoothstep(activeRange * 0.78, activeRange, dist);
                if (rangeFade <= 0.001)
                {
                    return 0.0;
                }

                float angle = atan2(delta.y, delta.x);
                if (angle < 0.0)
                {
                    angle += 6.28318530718; // [0, 2*PI)
                }

                float binCenter = (angle / 6.28318530718) * _RayCount;
                float spread = _PenumbraBins;
                float soft = max(0.05, _EdgeSoftness);

                // 5-punktowe wygładzanie kątowe (penumbra) daje subtelne, miękkie przejście cienia na krawędziach murów.
                float v0 = 1.0 - smoothstep(_WallPeekMargin, _WallPeekMargin + soft, dist - SamplePolarDist(binCenter, rowV));
                float v1 = 1.0 - smoothstep(_WallPeekMargin, _WallPeekMargin + soft, dist - SamplePolarDist(binCenter - spread * 0.5, rowV));
                float v2 = 1.0 - smoothstep(_WallPeekMargin, _WallPeekMargin + soft, dist - SamplePolarDist(binCenter + spread * 0.5, rowV));
                float v3 = 1.0 - smoothstep(_WallPeekMargin, _WallPeekMargin + soft, dist - SamplePolarDist(binCenter - spread, rowV));
                float v4 = 1.0 - smoothstep(_WallPeekMargin, _WallPeekMargin + soft, dist - SamplePolarDist(binCenter + spread, rowV));

                float vis = v0 * 0.36 + (v1 + v2) * 0.22 + (v3 + v4) * 0.10;
                return saturate(vis) * rangeFade;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                // Suma widoczności obu graczy: jeśli KTÓRYKOLWIEK z kotów (Kuro lub Shiro) widzi dany obszar,
                // obszar jest w pełni rozjaśniony. Elementy za ścianą niewidoczne dla żadnego gracza są subtelnie przyciemnione.
                float vis1 = ComputePlayerVisibility(IN.worldPos.xy, _Player1Data, 0.25);
                float vis2 = ComputePlayerVisibility(IN.worldPos.xy, _Player2Data, 0.75);
                float combinedVis = max(vis1, vis2);

                fixed4 col = _OcclusionColor * IN.color;
                col.a *= (1.0 - combinedVis);
                return col;
            }
            ENDCG
        }
    }
}

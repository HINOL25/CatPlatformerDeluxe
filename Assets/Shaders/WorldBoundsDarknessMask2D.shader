Shader "Custom/WorldBoundsDarknessMask2D"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _VoidColor ("Out-Of-Bounds Void Color", Color) = (0.01, 0.012, 0.02, 1.0)
        _WallPadding ("Room Wall Padding (World Units)", Range(0.0, 5.0)) = 1.1
        _EdgeFeather ("Outer Edge Feather (World Units)", Range(0.05, 5.0)) = 0.75
        [HideInInspector] _PlayableRectCount ("Playable Rect Count", Float) = 0
        [HideInInspector] _UseTileDistTex ("Use Tilemap Distance Texture", Float) = 0
        [HideInInspector] _TileDistScale ("Tilemap Distance Encode Scale", Float) = 12.0
        [HideInInspector] _TileBoundsMinMax ("Tilemap World Bounds (minX,minY,maxX,maxY)", Vector) = (0, 0, 1, 1)
        [HideInInspector] _TileDistTex ("Tilemap Distance Texture", 2D) = "white" {}
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+60"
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

            fixed4 _VoidColor;
            float _WallPadding;
            float _EdgeFeather;

            // Prostokąty dozwolonych pokoi/stref gry: xy = min (lewy-dolny), zw = max (prawy-górny) w przestrzeni świata.
            float4 _PlayableRects[64];
            float _PlayableRectCount;

            // Live mapa odległości (SDF) generowana na bieżąco z GroundTilemap (0 = wnętrze pokoju, 1 = _TileDistScale jednostek w skale/pustce).
            sampler2D _TileDistTex;
            float _UseTileDistTex;
            float _TileDistScale;
            float4 _TileBoundsMinMax;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.uv = IN.texcoord;
                OUT.worldPos = mul(unity_ObjectToWorld, IN.vertex).xyz;
                OUT.color = IN.color;
                return OUT;
            }

            // Dokładna funkcja odległości ze znakiem (SDF) do prostokąta 2D.
            // <= 0 wewnątrz prostokąta, > 0 na zewnątrz (w jednostkach świata).
            float sdBox(float2 p, float2 bMin, float2 bMax)
            {
                float2 center = 0.5 * (bMin + bMax);
                float2 halfSize = 0.5 * (bMax - bMin);
                float2 d = abs(p - center) - halfSize;
                return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0);
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                int count = min((int)round(_PlayableRectCount), 64);
                bool hasTileTex = (_UseTileDistTex > 0.5);

                if (count <= 0 && !hasTileTex)
                {
                    return fixed4(0.0, 0.0, 0.0, 0.0);
                }

                float minDist = 100000.0;

                // 1. Odległość od wszystkich prostokątów MapRoomZone + ExtraPlayableRects
                for (int i = 0; i < count; i++)
                {
                    float4 r = _PlayableRects[i];
                    float d = sdBox(IN.worldPos.xy, r.xy, r.zw);
                    minDist = min(minDist, d);
                }

                // 2. Odległość od wyrzeźbionych wnętrz pokoi bezpośrednio z GroundTilemap (live przy malowaniu/wycieraniu!)
                if (hasTileTex)
                {
                    float2 bMin = _TileBoundsMinMax.xy;
                    float2 bMax = _TileBoundsMinMax.zw;
                    float2 bSize = max(bMax - bMin, float2(0.001, 0.001));
                    float2 tileUv = (IN.worldPos.xy - bMin) / bSize;

                    if (tileUv.x >= 0.0 && tileUv.x <= 1.0 && tileUv.y >= 0.0 && tileUv.y <= 1.0)
                    {
                        float dTile = tex2D(_TileDistTex, tileUv).r * _TileDistScale;
                        minDist = min(minDist, dTile);
                    }
                    else
                    {
                        float dOut = sdBox(IN.worldPos.xy, bMin, bMax) + _TileDistScale;
                        minDist = min(minDist, dOut);
                    }
                }

                // Wewnątrz dowolnego pokoju (+ margines ścian _WallPadding) maska jest w 100% przezroczysta.
                // Poza granicami gry płynnie (ale szybko) przechodzi w pełną, nieprzeniknioną czerń —
                // żaden gracz ani światło nie odsłoni tego, co leży poza granicami mapy!
                float feather = max(0.01, _EdgeFeather);
                float outsideAlpha = smoothstep(_WallPadding, _WallPadding + feather, minDist);

                fixed4 col = _VoidColor * IN.color;
                col.a *= outsideAlpha;
                return col;
            }
            ENDCG
        }
    }
}

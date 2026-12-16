Shader "Custom/SunbeamGodRays2D"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _RayColor ("Ray Color", Color) = (1.0, 0.95, 0.78, 0.24)
        _BeamCount ("Beam Frequency", Range(1.0, 12.0)) = 4.5
        _Slant ("Slant Angle Offset", Range(-1.2, 1.2)) = 0.38
        _ScrollSpeed ("Drift Speed", Range(-1.0, 1.0)) = 0.08
        _ShimmerSpeed ("Shimmer Speed", Range(0.0, 4.0)) = 0.85
        _Softness ("Edge Softness", Range(0.05, 0.45)) = 0.22
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+20"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha One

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
                float4 color : COLOR;
            };

            fixed4 _RayColor;
            float _BeamCount;
            float _Slant;
            float _ScrollSpeed;
            float _ShimmerSpeed;
            float _Softness;

            v2f vert(appdata_t IN)
            {
                v2f OUT;
                OUT.vertex = UnityObjectToClipPos(IN.vertex);
                OUT.uv = IN.texcoord;
                OUT.color = IN.color;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                // Ukośne smugi światła słonecznego opadające z góry (klimat Hollow Knight: Greenpath / Ori).
                float slantedX = IN.uv.x + (1.0 - IN.uv.y) * _Slant;
                float t = _Time.y;

                float wave1 = sin((slantedX * _BeamCount + t * _ScrollSpeed) * 6.2831853) * 0.5 + 0.5;
                float wave2 = sin((slantedX * (_BeamCount * 1.73) - t * (_ScrollSpeed * 0.65) + 1.3) * 6.2831853) * 0.5 + 0.5;
                float beams = pow(saturate(wave1 * 0.65 + wave2 * 0.45), 2.1);

                float shimmer = 0.84 + 0.16 * sin(t * _ShimmerSpeed + slantedX * 9.0);

                // Miękkie wygaszanie na bokach oraz w dół (silniejsze u góry, rozproszone przy ziemi).
                float fadeSides = smoothstep(0.0, _Softness, IN.uv.x) * smoothstep(0.0, _Softness, 1.0 - IN.uv.x);
                float fadeTop = smoothstep(1.0, 0.86, IN.uv.y);
                float fadeBottom = pow(saturate(IN.uv.y), 1.35);

                fixed4 col = _RayColor * IN.color;
                col.a *= beams * shimmer * fadeSides * fadeTop * fadeBottom;
                return col;
            }
            ENDCG
        }
    }
}

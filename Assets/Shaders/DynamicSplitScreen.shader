Shader "Custom/DynamicSplitScreen"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Tex1 ("Player 1 Texture", 2D) = "black" {}
        _Tex2 ("Player 2 Texture", 2D) = "black" {}
        _SplitNormal ("Split Normal (Screen Space)", Vector) = (1, 0, 0, 0)
        _Aspect ("Screen Aspect", Float) = 1.77778
        _LineThickness ("Divider Thickness", Range(0.0, 0.03)) = 0.006
        _LineColor ("Divider Color", Color) = (0.95, 0.95, 0.98, 1)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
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
                float4 color : COLOR;
            };

            sampler2D _Tex1;
            sampler2D _Tex2;
            float4 _SplitNormal;
            float _Aspect;
            float _LineThickness;
            fixed4 _LineColor;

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
                float2 centered = (IN.uv - 0.5) * float2(_Aspect, 1.0);
                float2 n = normalize(_SplitNormal.xy + float2(1e-5, 0.0));
                float signedDist = dot(centered, n);

                fixed4 col1 = tex2D(_Tex1, IN.uv);
                fixed4 col2 = tex2D(_Tex2, IN.uv);

                float side = step(0.0, signedDist);
                fixed4 viewCol = lerp(col1, col2, side);

                float lineMask = 1.0 - smoothstep(_LineThickness * 0.65, _LineThickness, abs(signedDist));
                fixed4 finalCol = lerp(viewCol, _LineColor, lineMask * _LineColor.a);
                finalCol.a = IN.color.a;
                return finalCol;
            }
            ENDCG
        }
    }
}

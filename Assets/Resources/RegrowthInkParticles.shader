Shader "Regrowth/Ink Particles"
{
    Properties
    {
        _MainTex ("Particle texture", 2D) = "white" {}
        _InkColor ("Ink blue", Color) = (.04, .26, .42, .9)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 vertex : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            sampler2D _MainTex;
            float4 _InkColor;
            v2f vert(appdata input)
            {
                v2f output;
                output.vertex = UnityObjectToClipPos(input.vertex);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }
            float4 frag(v2f input) : SV_Target { return float4(_InkColor.rgb, input.color.a * _InkColor.a); }
            ENDCG
        }
    }
}

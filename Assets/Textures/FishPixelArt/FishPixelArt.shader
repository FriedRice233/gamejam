Shader "Fish/Consistent Pixel Art"
{
    Properties
    {
        [PerRendererData] _MainTex ("Animated sprite", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _FrameUV ("Current frame UV", Vector) = (0,0,1,1)
        _FrameLocal ("Current frame bounds", Vector) = (-0.5,-0.5,1,1)
        _GridDensity ("Logical pixels per local unit", Float) = 32
        _AlphaThreshold ("Hard pixel silhouette", Range(0,1)) = 0.45
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" "DisableBatching"="True" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize, _FrameUV, _FrameLocal, _Color;
            float _GridDensity, _AlphaThreshold;
            struct Input {float4 vertex:POSITION;float2 uv:TEXCOORD0;fixed4 color:COLOR;};
            struct Output {float4 vertex:SV_POSITION;float2 uv:TEXCOORD0;fixed4 color:COLOR;};
            Output vert(Input i)
            {Output o;o.vertex=UnityObjectToClipPos(i.vertex);o.uv=i.uv;o.color=i.color;return o;}

            // Shared palette keeps orange, cream/blue, mint, red and violet species distinct.
            // Quantize before vertex tint so damage flashes, shadow tints and death fades survive.
            static const float3 palette[40] = {
                float3(16,22,34)/255.,float3(28,45,64)/255.,float3(43,70,92)/255.,float3(69,99,123)/255.,
                float3(112,141,157)/255.,float3(165,189,193)/255.,float3(244,246,223)/255.,float3(255,228,170)/255.,
                float3(255,212,132)/255.,float3(212,176,138)/255.,float3(135,96,68)/255.,float3(158,73,44)/255.,
                float3(211,76,33)/255.,float3(247,106,33)/255.,float3(255,145,50)/255.,float3(255,182,83)/255.,
                float3(22,62,53)/255.,float3(36,96,75)/255.,float3(62,130,83)/255.,float3(109,172,96)/255.,
                float3(148,199,119)/255.,float3(19,120,107)/255.,float3(32,157,135)/255.,float3(50,199,161)/255.,
                float3(104,224,182)/255.,float3(161,239,208)/255.,float3(36,57,108)/255.,float3(54,94,154)/255.,
                float3(81,135,183)/255.,float3(120,180,207)/255.,float3(57,43,85)/255.,float3(96,69,125)/255.,
                float3(144,101,161)/255.,float3(180,145,189)/255.,float3(97,41,62)/255.,float3(164,57,80)/255.,
                float3(219,82,96)/255.,float3(241,128,125)/255.,float3(190,134,100)/255.,float3(239,178,138)/255.
            };
            fixed4 frag(Output i):SV_Target
            {
                float2 p=(i.uv-_FrameUV.xy)/_FrameUV.zw*_FrameLocal.zw+_FrameLocal.xy;
                p=(floor(p*_GridDensity)+0.5)/_GridDensity;
                float2 q=(p-_FrameLocal.xy)/_FrameLocal.zw;
                float inFrame=step(0,q.x)*step(q.x,1)*step(0,q.y)*step(q.y,1);
                float2 uv=clamp(_FrameUV.xy+q*_FrameUV.zw,
                    _FrameUV.xy+_MainTex_TexelSize.xy*0.5,
                    _FrameUV.xy+_FrameUV.zw-_MainTex_TexelSize.xy*0.5);
                fixed4 source=tex2D(_MainTex,uv);
                clip(source.a*inFrame-_AlphaThreshold);
                float3 rgb=source.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                rgb=LinearToGammaSpace(rgb);
                #endif
                float best=100;float3 selected=rgb;
                [unroll] for(int n=0;n<40;n++)
                {
                    float3 delta=rgb-palette[n];
                    float distance=dot(delta*delta,float3(0.30,0.50,0.20));
                    if(distance<best){best=distance;selected=palette[n];}
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                selected=GammaToLinearSpace(selected);
                #endif
                return float4(selected*_Color.rgb*i.color.rgb,_Color.a*i.color.a);
            }
            ENDCG
        }
    }
}

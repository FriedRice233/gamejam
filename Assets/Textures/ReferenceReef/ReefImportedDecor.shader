Shader "Reference Reef/Imported Decoration"
{
    Properties
    {
        [PerRendererData] _MainTex ("Original licensed sprite", 2D) = "white" {}
        _Color ("Tint", Color) = (0.6,0.7,0.8,1)
        _Silhouette ("Near silhouette", Range(0,1)) = 0
        _WaterOnly ("Behind terrain", Float) = 0
        _FadeAtPlayer ("Keep player clear", Float) = 0
        _Sway ("Foliage sway", Float) = 0.04
        _Height ("Local sprite height", Float) = 1
        _Haze ("Depth scattering", Range(0,1)) = 0
        _FogColor ("Scattered water light", Color) = (0.035,0.13,0.21,1)
        _TerrainMask ("Water mask", 2D) = "white" {}
        _ReferenceTex ("Reference", 2D) = "white" {}
        _MapRect ("World rectangle", Vector) = (-20,-44.75,104.5,58.8125)
        _PlayerViewport ("Player screen position", Vector) = (0.5,0.5,1.777,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Cull Off ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _TerrainMask, _ReferenceTex;
            float4 _Color, _MapRect, _PlayerViewport, _FogColor;
            float _Silhouette, _WaterOnly, _FadeAtPlayer, _Sway, _Height, _Haze;
            struct Input { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            struct Output { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; float2 world:TEXCOORD1; float4 screen:TEXCOORD2; };
            Output vert(Input v)
            {
                Output o;
                float tip=saturate(v.vertex.y / max(0.1,_Height));
                v.vertex.x += sin(_Time.y*0.65 + unity_ObjectToWorld._m03*0.43 + tip*1.7) * _Sway * tip*tip;
                o.vertex=UnityObjectToClipPos(v.vertex);
                o.uv=v.uv; o.color=v.color;
                o.world=mul(unity_ObjectToWorld,v.vertex).xy;
                o.screen=ComputeScreenPos(o.vertex);
                return o;
            }
            fixed4 frag(Output i):SV_Target
            {
                fixed4 tex=tex2D(_MainTex,i.uv);
                float luma=dot(tex.rgb,float3(0.2126,0.7152,0.0722));
                fixed4 result;
                result.rgb=lerp(luma.xxx,tex.rgb,0.7)*_Color.rgb*i.color.rgb;
                result.rgb=lerp(result.rgb,float3(0.012,0.033,0.056)*(0.75+luma*0.65),_Silhouette);
                result.rgb=lerp(result.rgb,_FogColor.rgb*lerp(0.45,1,saturate((i.world.y+42)/48)),_Haze);
                result.a=tex.a*_Color.a*i.color.a;
                if (_WaterOnly>0.5)
                {
                    float2 uv=(i.world-_MapRect.xy)/_MapRect.zw;
                    float3 ref=tex2D(_ReferenceTex,uv).rgb;
                    float water=smoothstep(0.03,0.12,ref.b-ref.r)*(1-smoothstep(0.73,0.95,ref.g/max(ref.b,0.001)));
                    result.a *=tex2D(_TerrainMask,uv).r*water;
                    float depth=lerp(0.5,1,saturate((i.world.y+40)/45));
                    result.rgb=lerp(result.rgb,float3(0.048,0.155,0.245)*depth,0.56);
                }
                if (_FadeAtPlayer>0.5)
                {
                    float2 d=(i.screen.xy/i.screen.w-_PlayerViewport.xy)*float2(_PlayerViewport.z,1);
                    result.a *=smoothstep(0.07,0.15,length(d));
                }
                return result;
            }
            ENDCG
        }
    }
}

Shader "Reference Reef/Water Passage"
{
    Properties
    {
        [PerRendererData] _MainTex ("Water source", 2D) = "white" {}
        _SampleRect ("Source UV rectangle", Vector) = (0,0,1,1)
        _PatchSize ("Opening size in pixels", Vector) = (32,32,0,0)
        _WaterPoints ("Adjacent water coordinates", Vector) = (0,0,1,1)
        _MatchWater ("Match adjoining water", Float) = 0
        _Vertical ("Vertical tunnel", Float) = 1
        _RouteClarity ("Open route visibility", Range(0,1)) = 0
        _Opacity ("Water patch opacity", Range(0,1)) = 1
        _MapRect ("World artwork rectangle", Vector) = (-20,-44.75,104.5,58.8125)
        _EnvironmentTint ("Water tint", Color) = (0.60,0.69,0.82,1)
        _Exposure ("Environment brightness", Range(0.2,1.5)) = 0.82
        _Saturation ("Environment saturation", Range(0,1.5)) = 0.78
        _Vignette ("Edge shade", Range(0,0.5)) = 0.22
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "ReefMood.cginc"
            sampler2D _MainTex;
            float4 _SampleRect;
            float4 _PatchSize;
            float4 _WaterPoints;
            float _MatchWater;
            float _Vertical;
            float _RouteClarity;
            float _Opacity;
            float4 _MapRect;
            struct Attributes { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            struct Varyings { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; float4 screen:TEXCOORD1; float2 mapUV:TEXCOORD2; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                o.screen = ComputeScreenPos(o.vertex);
                o.mapUV = (mul(unity_ObjectToWorld,v.vertex).xy - _MapRect.xy) / _MapRect.zw;
                return o;
            }
            fixed4 frag(Varyings i):SV_Target
            {
                fixed4 color = tex2D(_MainTex, i.uv) * i.color;
                float2 local = (i.uv - _SampleRect.xy) / _SampleRect.zw;
                if (_MatchWater > 0.5)
                {
                    fixed3 first = tex2D(_MainTex, _WaterPoints.xy).rgb;
                    fixed3 last = tex2D(_MainTex, _WaterPoints.zw).rgb;
                    fixed3 sampleCenter = tex2D(_MainTex, _SampleRect.xy + _SampleRect.zw * 0.5).rgb;
                    float axis = lerp(i.mapUV.x, i.mapUV.y, _Vertical);
                    float start = lerp(_WaterPoints.x, _WaterPoints.y, _Vertical);
                    float finish = lerp(_WaterPoints.z, _WaterPoints.w, _Vertical);
                    float t = (axis-start) / (abs(finish-start)>0.00001 ? finish-start : 0.00001);
                    color.rgb = lerp(first, last, saturate(t)) + clamp((color.rgb - sampleCenter) * 0.25, -0.015, 0.015);
                }
                float2 edge = min(local, 1-local) * _PatchSize.xy;
                // Only authored routes opt in. A soft blue center makes the
                // traversable gap legible without tinting the adjoining reef.
                float routeInterior = smoothstep(1.0, 7.0, min(edge.x, edge.y));
                color.rgb = lerp(color.rgb, fixed3(0.08, 0.43, 0.76),
                    _RouteClarity * routeInterior * 0.8);
                color.a *= saturate(min(edge.x, edge.y) / lerp(2.0, 5.0, _RouteClarity));
                color.a *= _Opacity;
                color.rgb = GradeReef(color.rgb, i.screen.xy / i.screen.w);
                return color;
            }
            ENDCG
        }
    }
}

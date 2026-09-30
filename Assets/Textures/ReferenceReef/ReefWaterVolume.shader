Shader "Reference Reef/Water Volume"
{
    Properties
    {
        _Mode ("0 water / 1 suspended light", Float) = 0
        _TerrainMask ("Water aperture", 2D) = "white" {}
        _MapRect ("World rectangle", Vector) = (-20,-44.75,104.5,58.8125)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _TerrainMask;
            float4 _MapRect; float _Mode;
            struct Input { float4 vertex:POSITION; };
            struct Output {float4 vertex:SV_POSITION;float2 world:TEXCOORD0;float2 local:TEXCOORD1;};
            Output vert(Input i)
            {
                Output o;o.vertex=UnityObjectToClipPos(i.vertex);
                o.world=mul(unity_ObjectToWorld,i.vertex).xy;o.local=i.vertex.xy;return o;
            }
            float hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
            fixed4 frag(Output i):SV_Target
            {
                float depth=saturate((i.world.y+44)/58);
                float3 water=lerp(float3(0.009,0.035,0.080),float3(0.048,0.205,0.34),pow(depth,0.9));
                float flow=sin(i.local.x*0.13+i.local.y*0.2)*0.5+0.5;
                water*=0.91+flow*0.12;
                if(_Mode<0.5) return float4(water,1);
                float shaftX=i.local.x+i.local.y*0.30+sin(_Time.y*0.13+i.local.y*0.12)*0.15;
                float beams=pow(saturate(0.5+0.5*sin(shaftX*0.51)),38);
                beams+=0.30*pow(saturate(0.5+0.5*sin(shaftX*0.94+2)),50);
                float2 q=i.local*float2(0.85,1.10)+float2(_Time.y*0.025,-_Time.y*0.055);
                float2 cell=floor(q);float n=hash(cell);
                float2 p=frac(q)-(float2(hash(cell+17),hash(cell+43))*0.7+0.15);
                float mote=(1-smoothstep(0.012,0.038,length(p)))*step(0.79,n);
                float alpha=(beams*0.11*lerp(0.35,1,depth)+mote*0.26)*tex2D(_TerrainMask,(i.world-_MapRect.xy)/_MapRect.zw).r;
                return float4(lerp(float3(0.11,0.30,0.35),float3(0.30,0.62,0.68),step(0.01,mote)),alpha);
            }
            ENDCG
        }
    }
}

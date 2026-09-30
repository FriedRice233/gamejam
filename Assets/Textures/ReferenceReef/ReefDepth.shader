Shader "Reference Reef/Depth Planes"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Color ("Layer tint", Color) = (0.03,0.12,0.19,0.5)
        _TerrainMask ("Navigable water mask", 2D) = "white" {}
        _ReferenceTex ("Stationary artwork", 2D) = "white" {}
        _MapRect ("World rectangle", Vector) = (-20,-44.75,104.5,58.8125)
        _Mode ("0 ruins / 1 foliage / 2 water light / 3 haze", Float) = 0
        _PlayerViewport ("Clear player area", Vector) = (0.5,0.5,1.777,0)
        _Sway ("Frond sway", Float) = 0.08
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
            sampler2D _MainTex, _TerrainMask, _ReferenceTex;
            float4 _Color, _MapRect, _PlayerViewport;
            float _Mode, _Sway;
            struct Attributes { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            struct Varyings
            {
                float4 vertex:SV_POSITION;
                float2 uv:TEXCOORD0;
                fixed4 color:COLOR;
                float2 world:TEXCOORD1;
                float2 plane:TEXCOORD2;
                float4 screen:TEXCOORD3;
            };
            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 position = v.vertex.xyz;
                if (_Mode < 0.5) position.xy = floor(position.xy * 32) / 32;
                if (_Mode > 0.5 && _Mode < 1.5)
                    position.x += sin(_Time.y * 0.7 + unity_ObjectToWorld._m03 * 0.37 + position.y * 0.4)
                        * _Sway * pow(saturate((position.y + 3.2) / 6.4), 1.7);
                o.vertex = UnityObjectToClipPos(float4(position, 1));
                o.uv = v.uv;
                o.color = v.color;
                o.world = mul(unity_ObjectToWorld, float4(position, 1)).xy;
                o.plane = position.xy;
                o.screen = ComputeScreenPos(o.vertex);
                return o;
            }
            float WaterWindow(float2 world)
            {
                float2 uv = (world - _MapRect.xy) / _MapRect.zw;
                float inMap = step(0, uv.x) * step(uv.x, 1) * step(0, uv.y) * step(uv.y, 1);
                float clear = tex2D(_TerrainMask, uv).r;
                float3 reference = tex2D(_ReferenceTex, uv).rgb;
                // Preserve colored coral, kelp and bright baked details in front of the distant planes.
                float water = smoothstep(0.025, 0.10, reference.b - reference.r)
                    * (1-smoothstep(0.72, 0.96, reference.g / max(reference.b, 0.001)));
                return clear * water * inMap;
            }
            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1,311.7))) * 43758.5453); }
            fixed4 frag(Varyings i):SV_Target
            {
                float2 screen = i.screen.xy / i.screen.w;
                fixed4 result = tex2D(_MainTex, i.uv) * i.color * _Color;
                if (_Mode < 0.5)
                {
                    result.a *= WaterWindow(i.world);
                    // Reuse the reference's stone grain in the independent geometry.
                    // Small pixels and eroded contrast keep the distant arch out of the actor plane.
                    float2 grainUV = float2(0.006,0.84) + frac(floor(i.plane*32)/32 * 0.48) * float2(0.036,0.052);
                    float3 grain = tex2D(_ReferenceTex,grainUV).rgb;
                    float masonry = dot(grain,float3(0.22,0.5,0.28));
                    result.rgb *= 0.6 + masonry * 5;
                    result.a *= 0.64 + masonry * 1.1;
                    // Blue atmospheric scattering separates deep silhouettes from the sharp terrain.
                    result.rgb *= lerp(0.58, 1.0, saturate((i.world.y + 43) / 52));
                }
                else if (_Mode < 1.5)
                {
                    float2 fromPlayer = (screen - _PlayerViewport.xy) * float2(_PlayerViewport.z, 1);
                    result.a *= smoothstep(0.12, 0.31, length(fromPlayer));
                    // Brighten only the outer sprig texture; the foreground stays a deep navy silhouette.
                    result.rgb = _Color.rgb * lerp(0.75, 1.5, dot(result.rgb / max(_Color.rgb, 0.001), float3(0.25,0.5,0.25)));
                }
                else if (_Mode < 2.5)
                {
                    float water = WaterWindow(i.world);
                    float2 p = i.plane;
                    float shaftX = p.x + p.y * 0.29 + sin(p.y * 0.17 + _Time.y * 0.16) * 0.3;
                    float shaft = pow(saturate(0.5 + 0.5 * sin(shaftX * 0.83)), 22);
                    shaft += 0.35 * pow(saturate(0.5 + 0.5 * sin(shaftX * 1.37 + 1.8)), 36);
                    float depth = lerp(0.28, 1, saturate((i.world.y + 36) / 46));
                    // Sparse drifting motes: two independent depths, different size and speed.
                    float2 cellUV = p * float2(1.18,1.4) + float2(_Time.y * 0.032, -_Time.y * 0.062);
                    float2 cell = floor(cellUV);
                    float n = Hash(cell);
                    float2 center = float2(Hash(cell+13), Hash(cell+47)) * 0.72 + 0.14;
                    float mote = (1-smoothstep(0.015,0.045,length(frac(cellUV)-center))) * step(0.86,n);
                    float pulse = 0.6 + 0.4 * sin(_Time.y * 0.7 + n * 30);
                    result.rgb = lerp(float3(0.13,0.44,0.50), float3(0.42,0.71,0.79), step(0.1,mote));
                    result.a = (shaft * 0.14 * depth + mote * 0.28 * pulse) * water * _Color.a;
                }
                else
                {
                    float2 uv = (i.world - _MapRect.xy) / _MapRect.zw;
                    result.rgb = _Color.rgb * lerp(0.4, 1.25, saturate((i.world.y + 40) / 48));
                    result.a = _Color.a * tex2D(_TerrainMask,uv).r;
                }
                return result;
            }
            ENDCG
        }
    }
}

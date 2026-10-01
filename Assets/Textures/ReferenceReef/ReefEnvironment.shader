Shader "Reference Reef/Environment"
{
    Properties
    {
        [PerRendererData] _MainTex ("Reference artwork", 2D) = "white" {}
        _DetailArtwork ("High resolution reef artwork", 2D) = "white" {}
        _UseDetailArtwork ("Use high resolution artwork", Float) = 0
        _EnvironmentTint ("Water tint", Color) = (0.60,0.69,0.82,1)
        _Exposure ("Environment brightness", Range(0.2,1.5)) = 0.82
        _Saturation ("Environment saturation", Range(0,1.5)) = 0.78
        _Vignette ("Edge shade", Range(0,0.5)) = 0.22
        _TerrainMask ("Solid reef and open water", 2D) = "black" {}
        _PassageMask ("Authored passage exclusion", 2D) = "black" {}
        _RemovalMask ("Removed wall regions", 2D) = "black" {}
        _OpeningRect ("Local wall opening UV", Vector) = (0,0,0,0)
        _HiddenWallRect ("Hidden wall area UV", Vector) = (0,0,0,0)
        _BackgroundRockRect ("Exposed background rock area UV", Vector) = (0,0,0,0)
        _BackgroundRockSample ("Background rock source UV", Vector) = (0,0,0,0)
        _OpeningWaterX ("Opening water sample X", Float) = 0.718
        _SeparateWater ("Render reef independently of water", Float) = 0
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
            sampler2D _DetailArtwork;
            sampler2D _TerrainMask;
            sampler2D _PassageMask;
            sampler2D _RemovalMask;
            float4 _OpeningRect;
            float4 _HiddenWallRect;
            float4 _BackgroundRockRect;
            float4 _BackgroundRockSample;
            float4 _MainTex_TexelSize;
            float _OpeningWaterX;
            float _SeparateWater;
            float _UseDetailArtwork;
            struct Attributes { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            struct Varyings { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; float4 screen:TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                o.screen = ComputeScreenPos(o.vertex);
                return o;
            }
            fixed4 frag(Varyings i):SV_Target
            {
                fixed4 reference = tex2D(_MainTex, i.uv) * i.color;
                fixed4 color = reference;
                // Higher resolution color shares the authored panorama UVs.
                // The original artwork remains authoritative for all cutouts.
                if (_UseDetailArtwork > 0.5)
                    color.rgb = tex2D(_DetailArtwork, i.uv).rgb * i.color.rgb;
                if (_SeparateWater > 0.5)
                {
                    float water = tex2D(_TerrainMask,i.uv).r;
                    // Keep coral along the rock contour; remove the flat painted fish/water
                    // in open chambers so the independent distant scenery can show through.
                    float2 d = float2(0.013,0.023);
                    float nearby = min(min(tex2D(_TerrainMask,i.uv+float2(d.x,0)).r,
                                           tex2D(_TerrainMask,i.uv-float2(d.x,0)).r),
                                       min(tex2D(_TerrainMask,i.uv+float2(0,d.y)).r,
                                           tex2D(_TerrainMask,i.uv-float2(0,d.y)).r));
                    nearby = min(nearby,min(min(tex2D(_TerrainMask,i.uv+d).r,tex2D(_TerrainMask,i.uv-d).r),
                        min(tex2D(_TerrainMask,i.uv+float2(d.x,-d.y)).r,tex2D(_TerrainMask,i.uv+float2(-d.x,d.y)).r)));
                    float blueWater = smoothstep(0.02,0.09,reference.b-reference.r)
                        * (1-smoothstep(0.67,0.93,reference.g/max(reference.b,0.001)));
                    float details = (1-nearby)*(1-blueWater);
                    color.a *= max(1-smoothstep(0,0.35,water),details);
                    color.a *= 1-tex2D(_PassageMask,i.uv).r;
                    // The collider mask is deliberately approximate. At some cliff edges it
                    // marks a strip of the painted blue sea as solid reef, leaving bright
                    // wedges over the independent dark water. Reject only bright blue sea
                    // pixels; the much darker blue rock remains opaque.
                    float paintedSea = blueWater * smoothstep(0.38,0.55,reference.b);
                    color.a *= 1-paintedSea;
                }
                float removed = tex2D(_RemovalMask,i.uv).r;
                // Feather the central passage into the authored cliff and sea.
                // A full rectangular replacement reads as a painted wall.
                float2 openingUV = (i.uv-_OpeningRect.xy) / max(_OpeningRect.zw-_OpeningRect.xy,0.00001);
                float curvedLeft = openingUV.x - 0.045 * (1-openingUV.y) * (1-openingUV.y);
                float opening = step(0.00001,_OpeningRect.z-_OpeningRect.x)
                    * smoothstep(0,0.09,curvedLeft)
                    * smoothstep(0,0.18,openingUV.y)
                    * smoothstep(0,0.08,1-openingUV.y)
                    * smoothstep(0,0.28,1-openingUV.x);
                // A tightly bounded visual cutout removes the marked stone pillar.
                // Zero bounds leave every other material unchanged.
                float2 hiddenEdge = min(i.uv-_HiddenWallRect.xy, _HiddenWallRect.zw-i.uv);
                float2 hiddenBlend = smoothstep(0, max(_MainTex_TexelSize.xy*0.5, 0.000001), hiddenEdge);
                float hiddenWall = step(0.00001, _HiddenWallRect.z-_HiddenWallRect.x)
                    * step(0.00001, _HiddenWallRect.w-_HiddenWallRect.y)
                    * hiddenBlend.x * hiddenBlend.y
                    // Fade only the water-side join; keep the removed pillar clear.
                    * smoothstep(0, _MainTex_TexelSize.x*10, _HiddenWallRect.z-i.uv.x);
                opening = max(opening, hiddenWall);
                if (_SeparateWater > 0.5) color.a *= 1-max(removed,opening);
                else
                {
                    // Overview uses the panorama's own clear blue-water column;
                    // gameplay reveals the independent water and parallax scenery.
                    fixed4 waterColor = tex2D(_MainTex,float2(0.50,0.78)) * i.color;
                    waterColor.rgb *= lerp(0.90,1.04,saturate((i.uv.y-0.54)/0.18));
                    color = lerp(color,waterColor,removed);
                    float2 localWaterUV = float2(
                        _OpeningWaterX + (i.uv.x-_OpeningRect.x)*0.1,i.uv.y);
                    fixed4 localWater = _UseDetailArtwork > 0.5
                        ? tex2D(_DetailArtwork,localWaterUV)
                        : tex2D(_MainTex,localWaterUV);
                    localWater *= i.color;
                    color = lerp(color,localWater,opening);
                }
                // Remove the southwest foreground ledge while exposing a darker
                // stone layer sampled from the reef below it. The same material
                // is used by gameplay and the M overview.
                float2 rockUV = (i.uv-_BackgroundRockRect.xy)
                    / max(_BackgroundRockRect.zw-_BackgroundRockRect.xy,0.00001);
                float roof = lerp(0.866667,0.5,saturate(rockUV.x));
                float recess = step(0.00001,_BackgroundRockRect.z-_BackgroundRockRect.x)
                    * step(0.00001,_BackgroundRockRect.w-_BackgroundRockRect.y)
                    * smoothstep(0,0.025,rockUV.x) * smoothstep(0,0.025,1-rockUV.x)
                    * smoothstep(0,0.025,rockUV.y) * smoothstep(0,0.025,roof-rockUV.y);
                float2 backgroundUV = lerp(_BackgroundRockSample.xy,_BackgroundRockSample.zw,saturate(rockUV));
                fixed3 backgroundRock = _UseDetailArtwork > 0.5
                    ? tex2D(_DetailArtwork,backgroundUV).rgb
                    : tex2D(_MainTex,backgroundUV).rgb;
                float rockLight = dot(backgroundRock,float3(0.2126,0.7152,0.0722));
                backgroundRock = lerp(rockLight*float3(0.48,0.68,1.0),backgroundRock,0.35)*0.62;
                color.rgb = lerp(color.rgb,backgroundRock*i.color.rgb,recess);
                color.a = lerp(color.a,i.color.a,recess);
                color.rgb = GradeReef(color.rgb, i.screen.xy / i.screen.w);
                return color;
            }
            ENDCG
        }
    }
}

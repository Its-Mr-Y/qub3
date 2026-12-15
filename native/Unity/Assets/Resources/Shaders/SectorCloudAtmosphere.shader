Shader "QUB3/SectorCloudAtmosphere"
{
    Properties
    {
        _MainTex("Original radial GLOW", 2D) = "white" {}
        _Color("Unmanaged source RGB / opacity", Color) = (1,1,1,.13)
        _VisualTime("Original visual time seconds", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            // Three SpriteMaterial defaults: NormalBlending, depthTest true, depthWrite false.
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float depth : TEXCOORD1; };
            sampler2D _MainTex;
            float4 _Color, _Qub3Fog;
            float _VisualTime;
            // Exact original public/_visualfx.js VIS_NOISE; GLSL fract/mix -> HLSL frac/lerp.
            float visualHash(float3 p)
            {
                p = frac(p * .1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }
            float visualNoise(float3 p)
            {
                float3 i = floor(p), f = frac(p);
                f = f * f * (3. - 2. * f);
                return lerp(
                    lerp(lerp(visualHash(i), visualHash(i + float3(1,0,0)), f.x),
                         lerp(visualHash(i + float3(0,1,0)), visualHash(i + float3(1,1,0)), f.x), f.y),
                    lerp(lerp(visualHash(i + float3(0,0,1)), visualHash(i + float3(1,0,1)), f.x),
                         lerp(visualHash(i + float3(0,1,1)), visualHash(i + float3(1,1,1)), f.x), f.y), f.z);
            }
            float visualFbm(float3 p)
            {
                float v = 0., a = .5;
                [unroll] for (int j = 0; j < 4; j++)
                {
                    v += a * visualNoise(p);
                    p = p * 2.03 + float3(7.1,3.2,5.7);
                    a *= .5;
                }
                return v;
            }
            v2f vert(appdata v)
            {
                v2f o;
                // Default Sprite.center=(.5,.5), sizeAttenuation=true, material.rotation=0.
                // Expand in the camera plane, not by facing the camera's POSITION. This also
                // follows camera roll and keeps source diameter constant under perspective.
                float4 center = mul(UNITY_MATRIX_MV, float4(0,0,0,1));
                float2 diameter = float2(length(unity_ObjectToWorld._m00_m10_m20),
                                         length(unity_ObjectToWorld._m01_m11_m21));
                center.xy += v.vertex.xy * diameter;
                o.pos = mul(UNITY_MATRIX_P, center);
                o.uv = v.uv;
                o.depth = -center.z;
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float4 glow = tex2D(_MainTex, i.uv);
                // Source map_fragment: float3(vMapUv*5., visualTime*.035).
                float cloud = visualFbm(float3(i.uv * 5., _VisualTime * .035));
                float wisps = smoothstep(.24, .77, cloud);
                float alpha = glow.a * _Color.a * (.35 + wisps * 1.9);
                // SpriteMaterial.fog defaults true: scene FogExp2, not radial distance fog.
                float fog = 1 - exp(-.00052 * .00052 * i.depth * i.depth);
                return float4(lerp(_Color.rgb * glow.rgb * (.8 + wisps * .55), _Qub3Fog.rgb, saturate(fog)), alpha);
            }
            ENDCG
        }
    }
    Fallback Off
}

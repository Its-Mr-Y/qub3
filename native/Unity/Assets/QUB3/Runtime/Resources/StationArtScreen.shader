Shader "QUB3/StationArtScreen"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "black" {}
        _Color ("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Lighting Off
        Blend OneMinusDstColor One
        ZWrite Off
        Cull Off
        ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 clipUV : TEXCOORD1;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            sampler2D _GUIClipTexture;
            float4x4 unity_GUIClipTextureMatrix;

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                float3 eyePos = UnityObjectToViewPos(v.vertex);
                o.clipUV = mul(unity_GUIClipTextureMatrix, float4(eyePos.xy, 0.0, 1.0)).xy;
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color * _Color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv);
                float clipA = tex2D(_GUIClipTexture, i.clipUV).a;
                // Key out baked dark-blue/slate backgrounds so module art matches every customizable UI theme.
                float luma = dot(c.rgb, float3(0.299, 0.587, 0.114));
                float blueBias = saturate((c.b - max(c.r, c.g)) * 2.2);
                float bgMask = smoothstep(0.08 + blueBias * 0.16, 0.24 + blueBias * 0.14, luma);
                float3 clean = max(0.0, c.rgb - float3(0.03, 0.06, 0.12) * (1.0 - bgMask));
                return fixed4(clean * bgMask * c.a * i.color.rgb * i.color.a * clipA, 1);
            }
            ENDCG
        }
    }
}

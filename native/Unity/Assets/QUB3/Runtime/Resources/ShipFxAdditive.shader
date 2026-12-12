Shader "QUB3/ShipFxAdditive"
{
    Properties { _Tint ("Tint", Color) = (1,1,1,1) _Radial ("Radial", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend One One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Tint;
            float _Radial;
            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 clip : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            v2f vert(appdata v)
            {
                v2f o;
                o.clip = UnityObjectToClipPos(v.vertex);
                o.color = v.color * _Tint;
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                // Browser radTex: white at canvas radius 0, .5 at 8/64 UV, zero at 32/64 UV.
                float r = length(i.uv - .5);
                float glow = r < .125 ? 1 - 4 * r : max(0, .5 - (r - .125) * (4.0 / 3.0));
                return i.color * lerp(1, glow, _Radial);
            }
            ENDCG
        }
    }
}

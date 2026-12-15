Shader "QUB3/ShipSurfaceCloak"
{
    Properties { _Color ("Original cloak", Color) = (0.624,0.847,1,0.16) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Back
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            float4 _Qub3Fog;
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 clip : SV_POSITION; float depth : TEXCOORD0; };
            v2f vert(appdata v)
            {
                v2f o;
                o.clip = UnityObjectToClipPos(v.vertex);
                o.depth = -UnityObjectToViewPos(v.vertex).z;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float fog = 1 - exp(-.00052 * .00052 * i.depth * i.depth);
                return fixed4(lerp(_Color.rgb, _Qub3Fog.rgb, saturate(fog)), _Color.a);
            }
            ENDCG
        }
    }
}

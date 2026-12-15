Shader "QUB3/FishingOpaqueTint"
{
    Properties { _Color ("Base color", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Blend Off
        ZWrite On
        ZTest LEqual
        Cull Back
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            fixed4 _Color;
            float4 _Qub3Fog;
            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Tint)
            UNITY_INSTANCING_BUFFER_END(Props)
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 clip : SV_POSITION; float depth : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.clip = UnityObjectToClipPos(v.vertex);
                o.depth = -UnityObjectToViewPos(v.vertex).z;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                fixed4 c = _Color * UNITY_ACCESS_INSTANCED_PROP(Props, _Tint);
                float fog = 1 - exp(-.00052 * .00052 * i.depth * i.depth);
                return fixed4(lerp(c.rgb, _Qub3Fog.rgb, saturate(fog)), c.a);
            }
            ENDCG
        }
    }
}

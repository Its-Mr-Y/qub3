Shader "QUB3/CockpitFlat"
{
    Properties { _Color ("Tint with alpha", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct input { float4 vertex : POSITION; };
            struct output { float4 vertex : SV_POSITION; };
            fixed4 _Color;
            output vert(input v) { output o; o.vertex = UnityObjectToClipPos(v.vertex); return o; }
            fixed4 frag(output i) : SV_Target { return _Color; }
            ENDCG
        }
    }
    Fallback Off
}

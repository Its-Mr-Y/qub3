Shader "QUB3/SpaceDust"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Color)
            UNITY_INSTANCING_BUFFER_END(Props)

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 col = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);

                // Centered [-1, 1] quad space (X = streak thickness, Y = streak length).
                float2 p = i.uv * 2.0 - 1.0;

                // Circular mask guarantees zero alpha at all quad edges (no rectangular clipping).
                float r = length(p);
                float edge = 1.0 - smoothstep(0.55, 1.0, r);

                // Sleek diamond/streak profile with 1.4x HDR core radiance for bloom glints.
                float diamond = pow(saturate(1.0 - (abs(p.x) * 1.15 + abs(p.y) * 0.70)), 2.6);
                float halo = pow(saturate(1.0 - r), 2.2);
                float core = exp(-dot(p * float2(3.8, 2.2), p * float2(3.8, 2.2)));

                float shape = saturate(halo * 0.35 + diamond * 0.45 + core * 0.65) * edge;
                float radiance = lerp(0.85, 1.40, core);
                return float4(col.rgb * radiance, saturate(col.a * shape));
            }
            ENDCG
        }
    }
    Fallback Off
}

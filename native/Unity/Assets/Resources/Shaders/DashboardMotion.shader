Shader "QUB3/DashboardMotion"
{
    Properties { _Enamel ("Baked vertex shading", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" }
        // Draw after the deck. Retain depth *between* voxels even when the
        // destination is the bloom compositor's 16 bit depth buffer.
        Cull Back ZWrite On ZTest LEqual
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct input { float4 pos : POSITION; float3 normal : NORMAL; float4 color : COLOR; };
            struct output { float4 pos : SV_POSITION; float3 color : COLOR; };
            float _Enamel;
            output vert(input v)
            {
                output o;
                o.pos = UnityObjectToClipPos(v.pos);
                o.pos.z = lerp(UNITY_NEAR_CLIP_VALUE * o.pos.w, o.pos.z, .04);
                o.color = v.color.rgb;
                if (_Enamel < .5)
                {
                    float3 n = normalize(mul((float3x3)UNITY_MATRIX_IT_MV, v.normal));
                    o.color *= .77 + dot(n, float3(-.12, .3, .22));
                }
                return o;
            }
            fixed4 frag(output i) : SV_Target { return fixed4(i.color, 1); }
            ENDCG
        }
    }
    Fallback Off
}

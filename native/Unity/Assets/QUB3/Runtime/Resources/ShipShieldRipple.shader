Shader "QUB3/ShipShieldRipple"
{
    Properties { _Age ("Source impact age", Float) = 1 _Localized ("Known hit", Float) = 0 _Hit ("Local hit", Vector) = (0,0,1,0) }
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
            float _Age, _Localized;
            float3 _Hit;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { float4 clip : SV_POSITION; float3 local : TEXCOORD0; float3 normal : TEXCOORD1; float3 view : TEXCOORD2; };
            v2f vert(appdata v)
            {
                v2f o;
                float4 mv = mul(UNITY_MATRIX_MV, v.vertex);
                o.clip = mul(UNITY_MATRIX_P, mv);
                o.local = v.vertex.xyz;
                o.normal = normalize(mul((float3x3)UNITY_MATRIX_IT_MV, v.normal));
                o.view = -mv.xyz;
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                // _visualfx.js shieldMat fragment, with the source's additive alpha.
                float fresnel = pow(1 - abs(dot(normalize(i.normal), normalize(i.view))), 2.5);
                float d = acos(clamp(dot(normalize(i.local), _Hit), -1, 1));
                float ripple = exp(-pow((d - (.12 + _Age * 3.1)) / .11, 2));
                float grid = pow(abs(sin(i.local.x * 25) * sin(i.local.y * 25) * sin(i.local.z * 25)), 8);
                float fade = pow(1 - _Age, 1.6);
                float a = fade * (fresnel * .35 + ripple * .75 * _Localized + grid * .12 + (1 - _Localized) * .10);
                return float4(lerp(float3(.12,.65,1), float3(.65,.95,1), ripple), min(.72, a));
            }
            ENDCG
        }
    }
}

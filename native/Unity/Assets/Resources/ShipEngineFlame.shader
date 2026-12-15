Shader "QUB3/ShipEngineFlame"
{
    Properties { _Color ("Color", Color) = (1,1,1,1) _Boost ("Boost", Float) = 0 _ExhaustTime ("Exhaust Time", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            float _Boost, _ExhaustTime;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct v2f { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; float3 view : TEXCOORD2; };
            v2f vert(appdata v)
            {
                v2f o;
                o.clip = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.n = UnityObjectToWorldNormal(v.normal);
                o.view = UnityWorldSpaceViewDir(mul(unity_ObjectToWorld, v.vertex).xyz);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                // Port of _visualfx.js plume fragment (t = 0 at base, 1 at apex).
                float time = _ExhaustTime;
                float t = i.uv.y;
                float facing = abs(dot(normalize(i.n), normalize(i.view)));
                float flow = .8 + .2 * sin(t * 41. - time * 23. + sin(i.uv.x * 25. + time * 4.));
                float rings = pow(.5 + .5 * cos(t * 39. - time * 7.), 8.) * _Boost;
                float a = pow(1. - t, 2.) * smoothstep(0., .07, t) * (.18 + .4 * facing) * flow;
                float3 c = lerp(_Color.rgb, float3(.85, .96, 1.), pow(1. - t, 3.) * .65) + rings * _Color.rgb * .45;
                return fixed4(c, a * .65);
            }
            ENDCG
        }
    }
}

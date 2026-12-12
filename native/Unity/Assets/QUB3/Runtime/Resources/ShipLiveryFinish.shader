Shader "QUB3/ShipLiveryFinish"
{
    Properties { _MainTex ("Source canvas livery", 2D) = "white" {} _Pattern ("Source skill pattern", Float) = 0 _EventHorizon ("Source Phong finish", Float) = 0 }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            #include "ShipSkillPatterns.cginc"
            sampler2D _MainTex;
            float _Pattern, _EventHorizon;
            float4 _Qub3SunColor, _Qub3HemiSky, _Qub3HemiGround, _Qub3Ambient, _Qub3Fog;
            float3 _Qub3SunDirection;
            struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; float4 color:COLOR; float2 uv:TEXCOORD0; float4 coord:TEXCOORD1; };
            struct v2f { float4 pos:SV_POSITION; float3 normal:TEXCOORD0; float3 world:TEXCOORD1; float depth:TEXCOORD2; float4 color:COLOR; float2 uv:TEXCOORD4; float4 coord:TEXCOORD5; float3 sourceNormal:TEXCOORD6; SHADOW_COORDS(3) };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.normal=UnityObjectToWorldNormal(v.normal);
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.depth=-UnityObjectToViewPos(v.vertex).z;
                o.color=v.color;
                o.uv=v.uv;
                o.coord=v.coord;
                // The exported Unity hull reflects original +Z; skill shaders use SOURCE normal.
                o.sourceNormal=float3(v.normal.x,v.normal.y,-v.normal.z);
                TRANSFER_SHADOW(o);
                return o;
            }
            float3 skillColor(float4 c, float3 n)
            {
                // Exact original skill ID switch, not rewards or ownership inference.
                if (_Pattern < 1.5) return mineral(c.xz);
                if (_Pattern < 2.5) return skimmer(c.xyz,normalize(n));
                if (_Pattern < 3.5) return salvage(c.xz);
                if (_Pattern < 4.5) return joinery(c.xz);
                if (_Pattern < 5.5) return circuit(c.xz);
                if (_Pattern < 6.5) return waybill(c.xz);
                return intercept(c.xz);
            }
            float4 frag(v2f i):SV_Target
            {
                float3 paint = _Pattern > .5 && i.coord.w < .5 ? skillColor(i.coord,i.sourceNormal) :
                    (_Pattern > .5 ? float3(1,1,1) : tex2D(_MainTex,i.uv).rgb);
                float3 n=normalize(i.normal), l=normalize(_Qub3SunDirection), v=normalize(_WorldSpaceCameraPos-i.world);
                float nl=saturate(dot(n,l))*SHADOW_ATTENUATION(i);
                float3 indirect=lerp(_Qub3HemiGround.rgb,_Qub3HemiSky.rgb,n.y*.5+.5)+_Qub3Ambient.rgb;
                float3 rgb=i.color.rgb*paint*(indirect+_Qub3SunColor.rgb*nl);
                if (_EventHorizon>.5)
                {
                    // Browser event-horizon is Phong (specular #9a61ce, shininess 24).
                    float spec=pow(saturate(dot(reflect(-l,n),v)),24)*nl;
                    rgb+=float3(.604,.380,.808)*_Qub3SunColor.rgb*spec;
                }
                float fog=1-exp(-.00052*.00052*i.depth*i.depth);
                return float4(lerp(rgb,_Qub3Fog.rgb,saturate(fog)),1);
            }
            ENDCG
        }
        Pass
        {
            Name "ShadowCaster" Tags { "LightMode"="ShadowCaster" } ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"
            struct v2f { V2F_SHADOW_CASTER; };
            v2f vertShadow(appdata_base v) { v2f o;TRANSFER_SHADOW_CASTER_NORMALOFFSET(o);return o; }
            float4 fragShadow(v2f i):SV_Target { SHADOW_CASTER_FRAGMENT(i) }
            ENDCG
        }
    }
}

Shader "QUB3/OriginalEnhancedFinish"
{
    Properties
    {
        _Metalness("Source metalness",Range(0,1))=.16
        _Roughness("Source roughness",Range(0,1))=.4
        _Clearcoat("Source clearcoat",Range(0,1))=.32
        _CoatRoughness("Source coat roughness",Range(0,1))=.22
        _EnvIntensity("Source sector env intensity",Float)=.55
        _GrainScale("Source grain roughness perturbation",Float)=.018
        _Detail("Source detail toggle",Range(0,1))=1
        _Environment("Private sector six-panel environment",Cube)="" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            struct appdata { float4 vertex:POSITION;float3 normal:NORMAL;float4 color:COLOR;float2 uv2:TEXCOORD1; };
            struct v2f { float4 pos:SV_POSITION;float3 normal:TEXCOORD0;float3 world:TEXCOORD1;
                float3 source:TEXCOORD2;float2 cavityDepth:TEXCOORD3;float4 color:COLOR;SHADOW_COORDS(4) };
            float4 _Qub3SunColor,_Qub3HemiSky,_Qub3HemiGround,_Qub3Ambient,_Qub3Fog;
            float3 _Qub3SunDirection;
            float _Metalness,_Roughness,_Clearcoat,_CoatRoughness,_EnvIntensity,_GrainScale,_Detail,_Qub3UltraFx;
            samplerCUBE _Environment;
            v2f vert(appdata v)
            {
                v2f o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.normal=UnityObjectToWorldNormal(v.normal);
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.source=float3(v.vertex.x,v.vertex.y,-v.vertex.z); // browser position, not Unity's mirrored Z
                o.cavityDepth=float2(v.uv2.x,-UnityObjectToViewPos(v.vertex).z);
                o.color=v.color;
                TRANSFER_SHADOW(o);
                return o;
            }
            float4 frag(v2f i):SV_Target
            {
                float3 n=normalize(i.normal);
                float3 viewVec=_WorldSpaceCameraPos-i.world;
                float3 view=dot(viewVec,viewVec)>1e-6?normalize(viewVec):float3(0,1,0);
                float3 sun=dot(_Qub3SunDirection,_Qub3SunDirection)>1e-6?normalize(_Qub3SunDirection):float3(0,1,0);
                float nl=saturate(dot(n,sun))*SHADOW_ATTENUATION(i),nv=saturate(dot(n,view));
                float phase=dot(i.source,float3(235,13,17));
                float grain=sin(phase)/(1+fwidth(phase));
                float rough=clamp(_Roughness+_Detail*grain*_GrainScale,.08,1);
                float3 albedo=i.color.rgb*(1-_Detail*i.cavityDepth.x*.32);
                float3 indirect=lerp(_Qub3HemiGround.rgb,_Qub3HemiSky.rgb,n.y*.5+.5)+_Qub3Ambient.rgb;
                float3 c=albedo*(1-_Metalness)*(indirect+_Qub3SunColor.rgb*nl);
                float3 halfVec=sun+view;
                float3 h=dot(halfVec,halfVec)>1e-6?normalize(halfVec):n;
                float nh=saturate(dot(n,h)),vh=saturate(dot(view,h));
                float a=max(.0525,rough*rough),a2=a*a,denom=nh*nh*(a2-1)+1;
                float D=a2/(UNITY_PI*denom*denom);
                float gv=nl*sqrt(a2+(1-a2)*nv*nv),gl=nv*sqrt(a2+(1-a2)*nl*nl);
                float visibility=.5/max(gv+gl,1e-6);
                float3 f0=lerp(float3(.04,.04,.04),albedo,_Metalness);
                float fresnel=exp2((-5.55473*vh-6.98316)*vh);
                float3 F=f0+(1-f0)*fresnel;
                c+=F*D*visibility*_Qub3SunColor.rgb*UNITY_PI*nl;
                float3 reflected=reflect(-view,n);
                c+=texCUBElod(_Environment,float4(reflected,rough*4)).rgb*F*_EnvIntensity;
                float coat=pow(saturate(dot(reflect(-sun,n),view)),lerp(8,128,1-_CoatRoughness));
                c+=_Clearcoat*coat*_Qub3SunColor.rgb*nl;
                if(_Qub3UltraFx>0.01)
                {
                    float coatFresnel=exp2((-5.55473*nv-6.98316)*nv);
                    c+=texCUBElod(_Environment,float4(reflected,_CoatRoughness*2.5)).rgb*(_Clearcoat*0.35*(0.15+0.85*coatFresnel))*_EnvIntensity*_Qub3UltraFx;
                    float rim=pow(1.0-nv,3.4);
                    c+=(_Qub3HemiSky.rgb*0.55+_Qub3SunColor.rgb*(0.16+0.28*nl))*rim*0.20*_Qub3UltraFx;
                }
                float fog=1-exp(-.00052*.00052*i.cavityDepth.y*i.cavityDepth.y);
                return float4(lerp(c,_Qub3Fog.rgb,saturate(fog)),1);
            }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="ForwardAdd" }
            Blend One One
            ZWrite Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vertAdd
            #pragma fragment fragAdd
            #pragma multi_compile_fwdadd_fullshadows
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            struct appdata { float4 vertex:POSITION;float3 normal:NORMAL;float4 color:COLOR;float2 uv2:TEXCOORD1; };
            struct v2f { float4 pos:SV_POSITION;float3 normal:TEXCOORD0;float3 world:TEXCOORD1;
                float3 source:TEXCOORD2;float2 cavityDepth:TEXCOORD3;float4 color:COLOR;UNITY_LIGHTING_COORDS(4, 5) };
            float4 _Qub3Fog;
            float _Metalness,_Roughness,_Clearcoat,_CoatRoughness,_GrainScale,_Detail;
            v2f vertAdd(appdata v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                o.pos=UnityObjectToClipPos(v.vertex);
                o.normal=UnityObjectToWorldNormal(v.normal);
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.source=float3(v.vertex.x,v.vertex.y,-v.vertex.z);
                o.cavityDepth=float2(v.uv2.x,-UnityObjectToViewPos(v.vertex).z);
                o.color=v.color;
                UNITY_TRANSFER_LIGHTING(o, float2(0,0));
                return o;
            }
            float4 fragAdd(v2f i):SV_Target
            {
                float3 n=normalize(i.normal);
                float3 viewVec=_WorldSpaceCameraPos-i.world;
                float3 view=dot(viewVec,viewVec)>1e-6?normalize(viewVec):float3(0,1,0);
                float3 lightVec=UnityWorldSpaceLightDir(i.world);
                float3 l=dot(lightVec,lightVec)>1e-6?normalize(lightVec):float3(0,1,0);
                UNITY_LIGHT_ATTENUATION(atten, i, i.world);
                float nl=saturate(dot(n,l)),nv=saturate(dot(n,view));
                float phase=dot(i.source,float3(235,13,17));
                float grain=sin(phase)/(1+fwidth(phase));
                float rough=clamp(_Roughness+_Detail*grain*_GrainScale,.08,1);
                float3 albedo=i.color.rgb*(1-_Detail*i.cavityDepth.x*.32);
                float3 lightCol=_LightColor0.rgb*(nl*atten);
                float3 c=albedo*(1-_Metalness)*lightCol;
                float3 halfVec=l+view;
                float3 h=dot(halfVec,halfVec)>1e-6?normalize(halfVec):n;
                float nh=saturate(dot(n,h)),vh=saturate(dot(view,h));
                float a=max(.0525,rough*rough),a2=a*a,denom=nh*nh*(a2-1)+1;
                float D=a2/(UNITY_PI*denom*denom);
                float gv=nl*sqrt(a2+(1-a2)*nv*nv),gl=nv*sqrt(a2+(1-a2)*nl*nl);
                float visibility=.5/max(gv+gl,1e-6);
                float3 f0=lerp(float3(.04,.04,.04),albedo,_Metalness);
                float fresnel=exp2((-5.55473*vh-6.98316)*vh);
                float3 F=f0+(1-f0)*fresnel;
                c+=F*D*visibility*lightCol*UNITY_PI;
                float coat=pow(saturate(dot(reflect(-l,n),view)),lerp(8,128,1-_CoatRoughness));
                c+=_Clearcoat*coat*lightCol;
                float fog=1-exp(-.00052*.00052*i.cavityDepth.y*i.cavityDepth.y);
                return float4(c*(1.0-saturate(fog)),0);
            }
            ENDCG
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"
            struct v2f { V2F_SHADOW_CASTER; };
            v2f vertShadow(appdata_base v) {v2f o;TRANSFER_SHADOW_CASTER_NORMALOFFSET(o);return o;}
            float4 fragShadow(v2f i):SV_Target {SHADOW_CASTER_FRAGMENT(i)}
            ENDCG
        }
    }
}

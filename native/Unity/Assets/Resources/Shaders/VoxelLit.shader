Shader "QUB3/OriginalVertexLit" {
Properties {
_Color("Color",Color)=(1,1,1,1)
_EmissionColor("Source emissive",Color)=(0,0,0,1)
_Standard("Source Standard material",Float)=0
_Metalness("Metalness",Range(0,1))=0
_Roughness("Roughness",Range(0,1))=.7
_GrainScale("Micro-Grain Scale",Range(0,1))=1
_FogScale("Fog Scale",Float)=1
}
SubShader { Tags { "RenderType"="Opaque" } Pass { Tags { "LightMode"="ForwardBase" }
CGPROGRAM
#pragma target 3.0
#pragma vertex vert
#pragma fragment frag
#pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
#include "UnityCG.cginc"
#include "AutoLight.cginc"
struct appdata { float4 vertex:POSITION;float3 normal:NORMAL;float4 color:COLOR; };
struct v2f { float4 pos:SV_POSITION;float3 normal:TEXCOORD0;float3 world:TEXCOORD1;float depth:TEXCOORD2;float3 objPos:TEXCOORD4;float4 color:COLOR; SHADOW_COORDS(3) };
float4 _EmissionColor;
float4 _Color,_Qub3SunColor,_Qub3HemiSky,_Qub3HemiGround,_Qub3Ambient,_Qub3Fog;
float3 _Qub3SunDirection;
float _Standard,_Metalness,_Roughness,_GrainScale,_FogScale,_Qub3EnvIntensity,_Qub3UltraFx;
samplerCUBE _Qub3EnvCube;
v2f vert(appdata v) {v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.normal=UnityObjectToWorldNormal(v.normal);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.objPos=v.vertex.xyz;o.depth=-UnityObjectToViewPos(v.vertex).z*_FogScale;o.color=v.color*_Color;TRANSFER_SHADOW(o);return o;}
float4 frag(v2f i):SV_Target {
float3 n=normalize(i.normal),l=dot(_Qub3SunDirection,_Qub3SunDirection)>1e-6?normalize(_Qub3SunDirection):float3(0,1,0);
float3 viewVec=_WorldSpaceCameraPos-i.world;
float3 v=dot(viewVec,viewVec)>1e-6?normalize(viewVec):float3(0,1,0);
float nl=saturate(dot(n,l))*SHADOW_ATTENUATION(i);
float3 albedo=i.color.rgb;
if(_Qub3UltraFx>0.01 && _GrainScale>0.01){
 float grainHash=frac(sin(dot(floor(i.objPos*4.0),float3(12.9898,78.233,37.719)))*43758.5453)*2.0-1.0;
 float grain=clamp(grainHash,-1.0,1.0)*0.014*_Qub3UltraFx*_GrainScale*saturate(dot(albedo,float3(1,1,1))*4.0);
 albedo=max(0.0,albedo+grain);
}
// Three's hemisphere + ambient irradiance and LIGHT_SCALE=PI cancel BRDF_Lambert's inverse PI.
float3 indirect=lerp(_Qub3HemiGround.rgb,_Qub3HemiSky.rgb,n.y*.5+.5)+_Qub3Ambient.rgb;
float3 c=albedo*(indirect+_Qub3SunColor.rgb*nl);
float nv=saturate(dot(n,v));
if(_Standard>.5){
 float3 halfVec=l+v;
 float3 h=dot(halfVec,halfVec)>1e-6?normalize(halfVec):n;
 float nh=saturate(dot(n,h)),vh=saturate(dot(v,h));
 float a=pow(max(_Roughness,.0525),2),a2=a*a;
 float denom=nh*nh*(a2-1)+1;
 float D=a2/(UNITY_PI*denom*denom);
 float gv=nl*sqrt(a2+(1-a2)*nv*nv),gl=nv*sqrt(a2+(1-a2)*nl*nl);
 float visibility=.5/max(gv+gl,1e-6);
 float3 f0=lerp(float3(.04,.04,.04),albedo,_Metalness);
 float fresnel=exp2((-5.55473*vh-6.98316)*vh);
 float3 F=f0+(1-f0)*fresnel;
 c=albedo*(1-_Metalness)*(indirect+_Qub3SunColor.rgb*nl)+F*(D*visibility)*(_Qub3SunColor.rgb*UNITY_PI*nl);
 // Enhanced graphics: scene.environment reflection (global intensity is 0 when unpublished).
 if(_Qub3EnvIntensity>0) c+=texCUBElod(_Qub3EnvCube,float4(reflect(-v,n),_Roughness*4)).rgb*F*_Qub3EnvIntensity;
} else if(_Qub3UltraFx>0.01){
 float3 halfVec=l+v;
 float3 h=dot(halfVec,halfVec)>1e-6?normalize(halfVec):n;
 float spec=pow(saturate(dot(n,h)),36.0);
 c+=_Qub3SunColor.rgb*(spec*nl*0.28*_Qub3UltraFx);
 if(_Qub3EnvIntensity>0){
  float fresnel=exp2((-5.55473*nv-6.98316)*nv);
  c+=texCUBElod(_Qub3EnvCube,float4(reflect(-v,n),3.2)).rgb*(0.04+0.14*fresnel)*_Qub3EnvIntensity*_Qub3UltraFx;
 }
}
if(_Qub3UltraFx>0.01){
 float rim=pow(1.0-nv,3.2);
 c+=(_Qub3HemiSky.rgb*0.65+_Qub3SunColor.rgb*(0.18+0.32*nl))*rim*0.24*_Qub3UltraFx;
}
// Source Lambert adds emissive after reflected lighting, before scene fog.
c += _EmissionColor.rgb;
float fog=1-exp(-.00052*.00052*i.depth*i.depth);
return float4(lerp(c,_Qub3Fog.rgb,saturate(fog)),1);
}
ENDCG
}
Pass { Tags { "LightMode"="ForwardAdd" } Blend One One ZWrite Off
CGPROGRAM
#pragma target 3.0
#pragma vertex vertAdd
#pragma fragment fragAdd
#pragma multi_compile_fwdadd_fullshadows
#include "UnityCG.cginc"
#include "Lighting.cginc"
#include "AutoLight.cginc"
struct appdata { float4 vertex:POSITION;float3 normal:NORMAL;float4 color:COLOR; };
struct v2f { float4 pos:SV_POSITION;float3 normal:TEXCOORD0;float3 world:TEXCOORD1;float depth:TEXCOORD2;float3 objPos:TEXCOORD5;float4 color:COLOR;UNITY_LIGHTING_COORDS(3, 4) };
float4 _Color,_Qub3Fog;
float _Standard,_Metalness,_Roughness,_GrainScale,_FogScale,_Qub3UltraFx;
v2f vertAdd(appdata v) {
v2f o;
UNITY_INITIALIZE_OUTPUT(v2f, o);
o.pos=UnityObjectToClipPos(v.vertex);
o.normal=UnityObjectToWorldNormal(v.normal);
o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
o.objPos=v.vertex.xyz;
o.depth=-UnityObjectToViewPos(v.vertex).z*_FogScale;
o.color=v.color*_Color;
UNITY_TRANSFER_LIGHTING(o, float2(0,0));
return o;
}
float4 fragAdd(v2f i):SV_Target {
float3 n=normalize(i.normal);
float3 viewVec=_WorldSpaceCameraPos-i.world;
float3 v=dot(viewVec,viewVec)>1e-6?normalize(viewVec):float3(0,1,0);
float3 lightVec=UnityWorldSpaceLightDir(i.world);
float3 l=dot(lightVec,lightVec)>1e-6?normalize(lightVec):float3(0,1,0);
UNITY_LIGHT_ATTENUATION(atten, i, i.world);
float nl=saturate(dot(n,l));
float3 albedo=i.color.rgb;
if(_Qub3UltraFx>0.01 && _GrainScale>0.01){
 float grainHash=frac(sin(dot(floor(i.objPos*4.0),float3(12.9898,78.233,37.719)))*43758.5453)*2.0-1.0;
 float grain=clamp(grainHash,-1.0,1.0)*0.014*_Qub3UltraFx*_GrainScale*saturate(dot(albedo,float3(1,1,1))*4.0);
 albedo=max(0.0,albedo+grain);
}
float3 lightCol=_LightColor0.rgb*(nl*atten);
float3 halfVec=l+v;
float3 h=dot(halfVec,halfVec)>1e-6?normalize(halfVec):n;
float3 c;
if(_Standard>.5){
 float nv=saturate(dot(n,v)),nh=saturate(dot(n,h)),vh=saturate(dot(v,h));
 float a=pow(max(_Roughness,.0525),2),a2=a*a;
 float denom=nh*nh*(a2-1)+1;
 float D=a2/(UNITY_PI*denom*denom);
 float gv=nl*sqrt(a2+(1-a2)*nv*nv),gl=nv*sqrt(a2+(1-a2)*nl*nl);
 float visibility=.5/max(gv+gl,1e-6);
 float3 f0=lerp(float3(.04,.04,.04),albedo,_Metalness);
 float fresnel=exp2((-5.55473*vh-6.98316)*vh);
 float3 F=f0+(1-f0)*fresnel;
 c=albedo*(1-_Metalness)*lightCol+F*(D*visibility)*(lightCol*UNITY_PI);
} else {
 float spec=pow(saturate(dot(n,h)),36.0);
 float specScale=lerp(0.14,0.28,saturate(_Qub3UltraFx));
 c=albedo*lightCol+_LightColor0.rgb*(spec*nl*atten*specScale);
}
float fog=1-exp(-.00052*.00052*i.depth*i.depth);
return float4(c*(1.0-saturate(fog)),0);
}
ENDCG
}
Pass { Name "ShadowCaster" Tags { "LightMode"="ShadowCaster" } ZWrite On ZTest LEqual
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
} }

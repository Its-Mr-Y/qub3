Shader "QUB3/FishingLit" {
Properties {
_Color("Original gear color",Color)=(1,1,1,1)
_Standard("Original MeshStandard vs Lambert",Float)=0
_Metalness("Source metalness",Range(0,1))=.65
_Roughness("Source roughness",Range(0,1))=.38
}
SubShader { Tags { "RenderType"="Opaque" } Pass { Tags { "LightMode"="ForwardBase" }
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#pragma multi_compile_instancing
#include "UnityCG.cginc"
struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
struct v2f { float4 pos:SV_POSITION; float3 normal:TEXCOORD0; float3 world:TEXCOORD1; float depth:TEXCOORD2; };
float4 _Color,_Qub3SunColor,_Qub3HemiSky,_Qub3HemiGround,_Qub3Ambient,_Qub3Fog;
float3 _Qub3SunDirection;
float _Standard,_Metalness,_Roughness,_Qub3EnvIntensity;
samplerCUBE _Qub3EnvCube;
v2f vert(appdata v) {UNITY_SETUP_INSTANCE_ID(v);v2f o;o.pos=UnityObjectToClipPos(v.vertex);
o.normal=UnityObjectToWorldNormal(v.normal);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
o.depth=-UnityObjectToViewPos(v.vertex).z;return o;}
float4 frag(v2f i):SV_Target {
float3 n=normalize(i.normal),l=normalize(_Qub3SunDirection),v=normalize(_WorldSpaceCameraPos-i.world);
float nl=saturate(dot(n,l));
float3 indirect=lerp(_Qub3HemiGround.rgb,_Qub3HemiSky.rgb,n.y*.5+.5)+_Qub3Ambient.rgb;
float3 c=_Color.rgb*(indirect+_Qub3SunColor.rgb*nl);
if(_Standard>.5){
 float3 h=normalize(l+v);float nv=saturate(dot(n,v)),nh=saturate(dot(n,h)),vh=saturate(dot(v,h));
 float a=pow(max(_Roughness,.0525),2),a2=a*a;
 float denom=nh*nh*(a2-1)+1;
 float D=a2/(UNITY_PI*denom*denom);
 float gv=nl*sqrt(a2+(1-a2)*nv*nv),gl=nv*sqrt(a2+(1-a2)*nl*nl);
 float visibility=.5/max(gv+gl,1e-6);
 float3 f0=lerp(float3(.04,.04,.04),_Color.rgb,_Metalness);
 float fresnel=exp2((-5.55473*vh-6.98316)*vh);
 float3 F=f0+(1-f0)*fresnel;
 c=_Color.rgb*(1-_Metalness)*(indirect+_Qub3SunColor.rgb*nl)+F*(D*visibility)*(_Qub3SunColor.rgb*UNITY_PI*nl);
 // Enhanced graphics: scene.environment reflection (global intensity is 0 when unpublished).
 if(_Qub3EnvIntensity>0) c+=texCUBElod(_Qub3EnvCube,float4(reflect(-v,n),_Roughness*4)).rgb*F*_Qub3EnvIntensity;
}
float fog=1-exp(-.00052*.00052*i.depth*i.depth);
return float4(lerp(c,_Qub3Fog.rgb,saturate(fog)),1);
}
ENDCG
} } }

Shader "QUB3/OriginalVertexLit" {
Properties {
_Color("Color",Color)=(1,1,1,1)
_Standard("Source Standard material",Float)=0
_Metalness("Metalness",Range(0,1))=0
_Roughness("Roughness",Range(0,1))=.7
}
SubShader { Tags { "RenderType"="Opaque" } Pass {
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
struct appdata { float4 vertex:POSITION;float3 normal:NORMAL;float4 color:COLOR; };
struct v2f { float4 vertex:SV_POSITION;float3 normal:TEXCOORD0;float3 world:TEXCOORD1;float depth:TEXCOORD2;float4 color:COLOR; };
float4 _Color,_Qub3SunColor,_Qub3HemiSky,_Qub3HemiGround,_Qub3Ambient,_Qub3Fog;
float3 _Qub3SunDirection;
float _Standard,_Metalness,_Roughness;
v2f vert(appdata v) {v2f o;o.vertex=UnityObjectToClipPos(v.vertex);o.normal=UnityObjectToWorldNormal(v.normal);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.depth=-UnityObjectToViewPos(v.vertex).z;o.color=v.color*_Color;return o;}
float4 frag(v2f i):SV_Target {
float3 n=normalize(i.normal),l=normalize(_Qub3SunDirection),v=normalize(_WorldSpaceCameraPos-i.world);
float nl=saturate(dot(n,l));
// Three's hemisphere + ambient irradiance and LIGHT_SCALE=PI cancel BRDF_Lambert's inverse PI.
float3 indirect=lerp(_Qub3HemiGround.rgb,_Qub3HemiSky.rgb,n.y*.5+.5)+_Qub3Ambient.rgb;
float3 c=i.color.rgb*(indirect+_Qub3SunColor.rgb*nl);
if(_Standard>.5){
 float3 h=normalize(l+v);float nv=saturate(dot(n,v)),nh=saturate(dot(n,h)),vh=saturate(dot(v,h));
 float a=pow(max(_Roughness,.0525),2),a2=a*a;
 float denom=nh*nh*(a2-1)+1;
 float D=a2/(UNITY_PI*denom*denom);
 float gv=nl*sqrt(a2+(1-a2)*nv*nv),gl=nv*sqrt(a2+(1-a2)*nl*nl);
 float visibility=.5/max(gv+gl,1e-6);
 float3 f0=lerp(float3(.04,.04,.04),i.color.rgb,_Metalness);
 float fresnel=exp2((-5.55473*vh-6.98316)*vh);
 float3 F=f0+(1-f0)*fresnel;
 c=i.color.rgb*(1-_Metalness)*(indirect+_Qub3SunColor.rgb*nl)+F*(D*visibility)*(_Qub3SunColor.rgb*UNITY_PI*nl);
}
float fog=1-exp(-.00052*.00052*i.depth*i.depth);
return float4(lerp(c,_Qub3Fog.rgb,saturate(fog)),1);
}
ENDCG
} } }

Shader "QUB3/OriginalCockpit" {
Properties {
_Color("Source color",Color)=(1,1,1,1)
_MainTex("Live native instrument",2D)="white"{}
_UseTexture("Projection",Float)=0
_Standard("Source Standard",Float)=0
_Metalness("Metalness",Range(0,1))=0
_Roughness("Roughness",Range(0,1))=.7
_Cull("Source culling",Float)=2
}
SubShader { Tags { "Queue"="Transparent" "RenderType"="Transparent" }
Pass { ZTest Always ZWrite Off Cull [_Cull] Blend SrcAlpha OneMinusSrcAlpha
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
struct appdata {float4 vertex:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0;};
struct v2f {float4 pos:SV_POSITION;float3 normal:TEXCOORD0;float3 world:TEXCOORD1;float2 uv:TEXCOORD2;};
float4 _Color,_Qub3SunColor,_Qub3HemiSky,_Qub3HemiGround,_Qub3Ambient;
float3 _Qub3SunDirection;
float _Standard,_Metalness,_Roughness,_UseTexture;
sampler2D _MainTex;
v2f vert(appdata v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.normal=UnityObjectToWorldNormal(v.normal);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.uv=v.uv;return o;}
float4 frag(v2f i):SV_Target{
float4 base=_Color;
if(_UseTexture>.5) return tex2D(_MainTex,i.uv)*base;
if(_Standard<.5) return base;
float3 n=normalize(i.normal),l=normalize(_Qub3SunDirection),v=normalize(_WorldSpaceCameraPos-i.world);
float nl=saturate(dot(n,l));
float3 indirect=lerp(_Qub3HemiGround.rgb,_Qub3HemiSky.rgb,n.y*.5+.5)+_Qub3Ambient.rgb;
float3 h=normalize(l+v);float nv=saturate(dot(n,v)),nh=saturate(dot(n,h)),vh=saturate(dot(v,h));
float a=pow(max(_Roughness,.0525),2),a2=a*a;
float denom=nh*nh*(a2-1)+1;
float D=a2/(UNITY_PI*denom*denom);
float gv=nl*sqrt(a2+(1-a2)*nv*nv),gl=nv*sqrt(a2+(1-a2)*nl*nl);
float visibility=.5/max(gv+gl,1e-6);
float3 f0=lerp(float3(.04,.04,.04),base.rgb,_Metalness);
float fresnel=exp2((-5.55473*vh-6.98316)*vh);
float3 F=f0+(1-f0)*fresnel;
float3 c=base.rgb*(1-_Metalness)*(indirect+_Qub3SunColor.rgb*nl)+F*(D*visibility)*(_Qub3SunColor.rgb*UNITY_PI*nl);
return float4(c,base.a);
}
ENDCG
}
} }

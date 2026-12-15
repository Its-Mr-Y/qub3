Shader "QUB3/CreatureLit" {
Properties { _Color("Source palette",Color)=(1,1,1,1) }
SubShader { Tags {"RenderType"="Opaque"} Pass { Tags {"LightMode"="ForwardBase"}
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
struct appdata {float4 vertex:POSITION;float3 normal:NORMAL;};
struct v2f {float4 pos:SV_POSITION;float3 normal:TEXCOORD0;float depth:TEXCOORD1;};
float4 _Color,_LightColor0,_Qub3SunColor,_Qub3HemiSky,_Qub3HemiGround,_Qub3Ambient,_Qub3Fog;
float3 _Qub3SunDirection;
v2f vert(appdata v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.normal=UnityObjectToWorldNormal(v.normal);o.depth=-UnityObjectToViewPos(v.vertex).z;return o;}
float4 frag(v2f i):SV_Target {
float3 n=normalize(i.normal),c;
if(dot(_Qub3SunColor.rgb,float3(1,1,1))>.0001){
 float3 l=dot(_Qub3SunDirection,_Qub3SunDirection)>1e-6?normalize(_Qub3SunDirection):float3(0,1,0);
 float nl=saturate(dot(n,l));
 float3 indirect=lerp(_Qub3HemiGround.rgb,_Qub3HemiSky.rgb,n.y*.5+.5)+_Qub3Ambient.rgb;
 c=_Color.rgb*(indirect+_Qub3SunColor.rgb*nl);
}else{
 float3 hemi=ShadeSH9(float4(n,1));
 float3 l=dot(_WorldSpaceLightPos0.xyz,_WorldSpaceLightPos0.xyz)>1e-6?normalize(_WorldSpaceLightPos0.xyz):float3(0,1,0);
 float key=saturate(dot(n,l));
 c=_Color.rgb*(hemi+_LightColor0.rgb*key);
}
float fog=1-exp(-.00052*.00052*i.depth*i.depth);
return float4(lerp(c,_Qub3Fog.rgb,saturate(fog)),_Color.a);
}
ENDCG
} } }

Shader "QUB3/OriginalSky" {
Properties {_MainTex("Sector panorama",2D)="black"{} _StarMap("Rotating stars",2D)="black"{} _Angle("Star rotation",Float)=0}
SubShader { Tags {"Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox"} Cull Off ZWrite Off
Pass {
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
sampler2D _MainTex,_StarMap;float _Angle;
struct appdata {float4 vertex:POSITION;};struct v2f {float4 vertex:SV_POSITION;float3 dir:TEXCOORD0;};
v2f vert(appdata v){v2f o;o.vertex=UnityObjectToClipPos(v.vertex);o.dir=v.vertex.xyz;return o;}
float4 frag(v2f i):SV_Target {
float3 d=normalize(float3(i.dir.x,i.dir.y,-i.dir.z));
float2 uv=float2(atan2(d.z,d.x)/(2*UNITY_PI)+.5,asin(clamp(d.y,-1,1))/UNITY_PI+.5);
float3 panorama=tex2D(_MainTex,uv).rgb;
// Inverse of the source sphere's Rodrigues rotation: two turns/hour, no translation/parallax.
float3 axis=normalize(float3(.2,1,.12));float c=cos(_Angle),s=sin(_Angle);
float3 p=d*c-cross(axis,d)*s+axis*dot(axis,d)*(1-c);
float u=frac(atan2(p.z,-p.x)/(2*UNITY_PI)+1);
float2 stars=float2(u,asin(clamp(p.y,-1,1))/UNITY_PI+.5);
return float4(panorama+tex2D(_StarMap,stars).rgb*.85,1);
}
ENDCG
} } }

Shader "QUB3/CreatureLit" {
Properties { _Color("Source palette",Color)=(1,1,1,1) }
SubShader { Tags {"RenderType"="Opaque"} Pass { Tags {"LightMode"="ForwardBase"}
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
struct appdata {float4 vertex:POSITION;float3 normal:NORMAL;};
struct v2f {float4 pos:SV_POSITION;float3 normal:TEXCOORD0;};
float4 _Color; float4 _LightColor0;
v2f vert(appdata v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.normal=UnityObjectToWorldNormal(v.normal);return o;}
float4 frag(v2f i):SV_Target {float3 n=normalize(i.normal);float3 hemi=ShadeSH9(float4(n,1));float key=saturate(dot(n,normalize(_WorldSpaceLightPos0.xyz)));return float4(_Color.rgb*(hemi+_LightColor0.rgb*key),_Color.a);}
ENDCG
} } }

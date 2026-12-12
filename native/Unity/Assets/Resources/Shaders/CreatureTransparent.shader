Shader "QUB3/CreatureTransparent" {
Properties { _Color("Source palette",Color)=(1,1,1,.38) }
SubShader { Tags {"Queue"="Transparent" "RenderType"="Transparent"} Pass {Blend SrcAlpha OneMinusSrcAlpha ZWrite Off
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
struct appdata {float4 vertex:POSITION;float3 normal:NORMAL;};
struct v2f {float4 pos:SV_POSITION;float3 normal:TEXCOORD0;};
float4 _Color;float4 _LightColor0;
v2f vert(appdata v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.normal=UnityObjectToWorldNormal(v.normal);return o;}
float4 frag(v2f i):SV_Target {float3 n=normalize(i.normal);return float4(_Color.rgb*(ShadeSH9(float4(n,1))+_LightColor0.rgb*saturate(dot(n,normalize(_WorldSpaceLightPos0.xyz)))),_Color.a);}
ENDCG
} } }

Shader "QUB3/FishingBasic" {
Properties { _Color("Original unlit hook light",Color)=(1,1,1,1) }
SubShader { Tags { "RenderType"="Opaque" } Pass {
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
struct appdata { float4 vertex:POSITION; };
struct v2f { float4 pos:SV_POSITION; float depth:TEXCOORD0; };
float4 _Color,_Qub3Fog;
v2f vert(appdata v) {v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.depth=-UnityObjectToViewPos(v.vertex).z;return o;}
float4 frag(v2f i):SV_Target {float fog=1-exp(-.00052*.00052*i.depth*i.depth);
return float4(lerp(_Color.rgb,_Qub3Fog.rgb,saturate(fog)),1);}
ENDCG
} } }

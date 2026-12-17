Shader "QUB3/OriginalVertexGlow" {
Properties { _Color("Color",Color)=(1,1,1,1) _FogScale("Fog Scale",Float)=1 }
SubShader { Tags { "RenderType"="Opaque" } Pass {
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
struct appdata { float4 vertex:POSITION;float4 color:COLOR; };
struct v2f { float4 vertex:SV_POSITION;float4 color:COLOR;float depth:TEXCOORD0; };
fixed4 _Color;
float4 _Qub3Fog;
float _FogScale;
v2f vert(appdata v){v2f o;o.vertex=UnityObjectToClipPos(v.vertex);o.color=v.color*_Color;o.depth=-UnityObjectToViewPos(v.vertex).z;return o;}
fixed4 frag(v2f i):SV_Target { float d=i.depth*_FogScale; return float4(lerp(i.color.rgb,_Qub3Fog.rgb,saturate(1-exp(-.00052*.00052*d*d))),i.color.a); }
ENDCG
} } }

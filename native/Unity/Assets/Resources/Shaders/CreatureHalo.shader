Shader "QUB3/CreatureHalo" {
Properties { _MainTex("Source radial halo",2D)="white"{} _Color("Glow palette",Color)=(1,1,1,.35) }
SubShader { Tags {"Queue"="Transparent+1" "RenderType"="Transparent"} Pass {Cull Off ZWrite Off Blend SrcAlpha One
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
struct appdata {float4 vertex:POSITION;float2 uv:TEXCOORD0;};struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float depth:TEXCOORD1;};
sampler2D _MainTex;float4 _Color,_Qub3Fog;
v2f vert(appdata v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.depth=-UnityObjectToViewPos(v.vertex).z;return o;}
float4 frag(v2f i):SV_Target {float4 col=tex2D(_MainTex,i.uv)*_Color;float fog=1-exp(-.00052*.00052*i.depth*i.depth);return float4(lerp(col.rgb,_Qub3Fog.rgb,saturate(fog)),col.a);}
ENDCG
} } }

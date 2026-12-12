Shader "QUB3/CreatureHalo" {
Properties { _MainTex("Source radial halo",2D)="white"{} _Color("Glow palette",Color)=(1,1,1,.35) }
SubShader { Tags {"Queue"="Transparent+1" "RenderType"="Transparent"} Pass {Cull Off ZWrite Off Blend SrcAlpha One
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
struct appdata {float4 vertex:POSITION;float2 uv:TEXCOORD0;};struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
sampler2D _MainTex;float4 _Color;
v2f vert(appdata v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;return o;}
float4 frag(v2f i):SV_Target {return tex2D(_MainTex,i.uv)*_Color;}
ENDCG
} } }

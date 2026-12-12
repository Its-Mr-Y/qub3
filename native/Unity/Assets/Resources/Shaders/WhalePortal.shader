Shader "QUB3/WhalePortal" {
Properties { _MainTex("Source Canvas spiral",2D)="white"{} _Color("Source tint and opacity",Color)=(1,1,1,1) }
SubShader { Tags {"Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True"}
Pass { Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha ZWrite Off ZTest LEqual Cull Off
CGPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "UnityCG.cginc"
struct appdata {float4 vertex:POSITION;float2 uv:TEXCOORD0;};
struct v2f {float4 vertex:SV_POSITION;float2 uv:TEXCOORD0;float depth:TEXCOORD1;};
sampler2D _MainTex;float4 _Color,_Qub3Fog;
v2f vert(appdata v){v2f o;o.vertex=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.depth=-UnityObjectToViewPos(v.vertex).z;return o;}
float4 frag(v2f i):SV_Target{float4 c=tex2D(_MainTex,i.uv)*_Color;float fog=1-exp(-.00052*.00052*i.depth*i.depth);return float4(lerp(c.rgb,_Qub3Fog.rgb,saturate(fog)),c.a);}
ENDCG
} } Fallback Off }

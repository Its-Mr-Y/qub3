Shader "QUB3/SelectiveBloomFinishCandidate" {
Properties { _MainTex("Image",2D)="black" {} _GlowTex("Glow",2D)="black" {} }
SubShader { Cull Off ZWrite Off ZTest Always
    Pass { CGPROGRAM
        #pragma vertex vert_img
        #pragma fragment frag
        #include "UnityCG.cginc"
        sampler2D _MainTex; float4 _Axis;
        float4 frag(v2f_img i):SV_Target {
            float3 c=tex2D(_MainTex,i.uv).rgb*.227027;
            c+=tex2D(_MainTex,i.uv+_Axis.xy*1.384615).rgb*.316216;
            c+=tex2D(_MainTex,i.uv-_Axis.xy*1.384615).rgb*.316216;
            c+=tex2D(_MainTex,i.uv+_Axis.xy*3.230769).rgb*.070270;
            c+=tex2D(_MainTex,i.uv-_Axis.xy*3.230769).rgb*.070270;
            return float4(c,1);
        }
        ENDCG
    }
    Pass { CGPROGRAM
        #pragma vertex vert_img
        #pragma fragment frag
        #include "UnityCG.cginc"
        sampler2D _MainTex, _GlowTex; float _Strength;
        float4 frag(v2f_img i):SV_Target { return float4(tex2D(_MainTex,i.uv).rgb+tex2D(_GlowTex,i.uv).rgb*_Strength,1); }
        ENDCG
    }
} }

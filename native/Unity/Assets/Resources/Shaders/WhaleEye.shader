Shader "QUB3/WhaleEye"
{
    Properties
    {
        _MainTex("Original radial GLOW", 2D) = "white" {}
        _Color("Source eye tint / opacity", Color) = (1,1,1,.47)
        _ClipEnabled("Whale portal clip",Float)=0
        _ClipNormal("Whale portal direction",Vector)=(0,0,1,0)
        _ClipPoint("Whale portal point",Vector)=(0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            // Three SpriteMaterial defaults: NormalBlending, depthTest true, depthWrite false.
            Blend SrcAlpha One, One One
            ZWrite Off
            ZTest LEqual
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float depth : TEXCOORD1; float3 world : TEXCOORD2; };
            sampler2D _MainTex;
            float4 _Color, _Qub3Fog,_ClipNormal,_ClipPoint; float _ClipEnabled;
            v2f vert(appdata v)
            {
                v2f o;
                // Default Sprite.center=(.5,.5), sizeAttenuation=true, material.rotation=0.
                // Expand in the camera plane, not by facing the camera's POSITION. This also
                // follows camera roll and keeps source diameter constant under perspective.
                float4 center = mul(UNITY_MATRIX_MV, float4(0,0,0,1));
                float2 diameter = float2(length(unity_ObjectToWorld._m00_m10_m20),
                                         length(unity_ObjectToWorld._m01_m11_m21));
                center.xy += v.vertex.xy * diameter;
                o.pos = mul(UNITY_MATRIX_P, center);
                o.uv = v.uv;
                o.depth = -center.z; o.world = mul(unity_ObjectToWorld,float4(0,0,0,1)).xyz;
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                if (_ClipEnabled>.5) clip(-dot(i.world-_ClipPoint.xyz,_ClipNormal.xyz));
                float4 glow = tex2D(_MainTex, i.uv);
                float alpha = glow.a * _Color.a;
                // SpriteMaterial.fog defaults true: scene FogExp2, not radial distance fog.
                float fog = 1 - exp(-.00052 * .00052 * i.depth * i.depth);
                return float4(lerp(_Color.rgb * glow.rgb, _Qub3Fog.rgb, saturate(fog)), alpha);
            }
            ENDCG
        }
    }
    Fallback Off
}

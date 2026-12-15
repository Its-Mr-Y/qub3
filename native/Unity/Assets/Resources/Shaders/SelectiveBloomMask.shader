Shader "QUB3/SelectiveBloomMaskCandidate" {
Properties { _Color("Source tint",Color)=(1,1,1,1) }
SubShader { Tags { "RenderType"="Opaque" } Pass {
    ZWrite On ZTest LEqual Cull Back
    CGPROGRAM
    #pragma vertex vert
    #pragma fragment frag
    #include "UnityCG.cginc"
    struct vertex { float4 vertex:POSITION; float4 color:COLOR; };
    struct pixel { float4 pos:SV_POSITION; float4 color:COLOR; float4 screen:TEXCOORD0; float eye:TEXCOORD1; };
    UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
    float4 _Color;
    pixel vert(vertex v) {
        pixel o; o.pos=UnityObjectToClipPos(v.vertex); o.color=v.color*_Color;
        o.screen=ComputeScreenPos(o.pos); o.eye=-UnityObjectToViewPos(v.vertex).z;
        return o;
    }
    float4 frag(pixel i):SV_Target {
        // Browser mask draws the non-bloom scene dark, so foreground opaque hulls
        // hide source glow. The main camera depth prepass is a bounded approximation:
        // built-in depth excludes transparent/draw-order-dependent occluders.
        float sceneEye=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(
            _CameraDepthTexture, UNITY_PROJ_COORD(i.screen)));
        sceneEye += max(0.05, sceneEye * 0.002);
        if(i.eye>sceneEye) discard;
        return float4(i.color.rgb,1);
    }
    ENDCG
} } }

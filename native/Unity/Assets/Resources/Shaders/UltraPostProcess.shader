Shader "QUB3/UltraPostProcess"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "black" {}
        _BlendTex ("Blend Texture", 2D) = "black" {}
        _BloomTex ("Bloom Texture", 2D) = "black" {}
        _Threshold ("Threshold", Float) = 0.80
        _Knee ("Knee", Float) = 0.42
        _BloomIntensity ("Bloom Intensity", Float) = 0.48
        _Anamorphic ("Anamorphic", Float) = 0.28
        _Scatter ("Scatter", Float) = 0.68
        _ToneStrength ("Tone Strength", Float) = 0.48
        _Saturation ("Saturation", Float) = 1.06
        _Vignette ("Vignette", Float) = 0.13
        _SsrStrength ("SSR Strength", Float) = 0.0
        _SsaoStrength ("SSAO Strength", Float) = 0.0
        _GodRayStrength ("God Ray Strength", Float) = 0.0
        _ChromaticStrength ("Chromatic Strength", Float) = 0.0
        _SunScreenPos ("Sun Screen Pos", Vector) = (0.5, 0.5, 0.0, 0.0)
    }

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        // Pass 0: Prefilter (NaN/Inf firefly clamp + smooth quadratic knee threshold)
        Pass
        {
            Name "Prefilter"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Threshold;
            float _Knee;

            float4 frag(v2f_img i) : SV_Target
            {
                float3 raw = tex2D(_MainTex, i.uv).rgb;
                float3 c = (raw.r == raw.r && raw.g == raw.g && raw.b == raw.b)
                    ? min(max(raw, 0.0), 12.0) : float3(0.0, 0.0, 0.0);
                float br = max(c.r, max(c.g, c.b));
                float rq = clamp(br - _Threshold + _Knee, 0.0, 2.0 * _Knee);
                rq = (rq * rq) / max(4.0 * _Knee, 1e-4);
                float contrib = max(max(rq, br - _Threshold), 0.0) / max(br, 1e-4);
                return float4(c * contrib, 1.0);
            }
            ENDCG
        }

        // Pass 1: Downsample (13-tap Jimenez firefly-safe Karis-weighted filter)
        Pass
        {
            Name "Downsample"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;

            float KarisWeight(float3 c)
            {
                float luma = max(dot(c, float3(0.2126, 0.7152, 0.0722)), 0.0);
                return 1.0 / (1.0 + luma);
            }

            float4 frag(v2f_img i) : SV_Target
            {
                float2 t = _MainTex_TexelSize.xy;
                float3 A = max(tex2D(_MainTex, i.uv + t * float2(-2.0,  2.0)).rgb, 0.0);
                float3 B = max(tex2D(_MainTex, i.uv + t * float2( 0.0,  2.0)).rgb, 0.0);
                float3 C = max(tex2D(_MainTex, i.uv + t * float2( 2.0,  2.0)).rgb, 0.0);
                float3 D = max(tex2D(_MainTex, i.uv + t * float2(-1.0,  1.0)).rgb, 0.0);
                float3 E = max(tex2D(_MainTex, i.uv + t * float2( 1.0,  1.0)).rgb, 0.0);
                float3 F = max(tex2D(_MainTex, i.uv + t * float2(-2.0,  0.0)).rgb, 0.0);
                float3 G = max(tex2D(_MainTex, i.uv).rgb, 0.0);
                float3 H = max(tex2D(_MainTex, i.uv + t * float2( 2.0,  0.0)).rgb, 0.0);
                float3 I = max(tex2D(_MainTex, i.uv + t * float2(-1.0, -1.0)).rgb, 0.0);
                float3 J = max(tex2D(_MainTex, i.uv + t * float2( 1.0, -1.0)).rgb, 0.0);
                float3 K = max(tex2D(_MainTex, i.uv + t * float2(-2.0, -2.0)).rgb, 0.0);
                float3 L = max(tex2D(_MainTex, i.uv + t * float2( 0.0, -2.0)).rgb, 0.0);
                float3 M = max(tex2D(_MainTex, i.uv + t * float2( 2.0, -2.0)).rgb, 0.0);

                float3 box0 = (D + E + I + J) * 0.25;
                float3 box1 = (A + B + F + G) * 0.25;
                float3 box2 = (B + C + G + H) * 0.25;
                float3 box3 = (F + G + K + L) * 0.25;
                float3 box4 = (G + H + L + M) * 0.25;

                float w0 = 0.500 * KarisWeight(box0);
                float w1 = 0.125 * KarisWeight(box1);
                float w2 = 0.125 * KarisWeight(box2);
                float w3 = 0.125 * KarisWeight(box3);
                float w4 = 0.125 * KarisWeight(box4);

                float wSum = max(w0 + w1 + w2 + w3 + w4, 1e-5);
                float3 result = (box0 * w0 + box1 * w1 + box2 * w2 + box3 * w3 + box4 * w4) / wSum;
                return float4(result, 1.0);
            }
            ENDCG
        }

        // Pass 2: Upsample (9-tap tent filter + optional horizontal anamorphic glint + _Scatter blend)
        Pass
        {
            Name "Upsample"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _BlendTex;
            float4 _MainTex_TexelSize;
            float _Anamorphic;
            float _Scatter;

            float4 frag(v2f_img i) : SV_Target
            {
                float2 t = _MainTex_TexelSize.xy;
                float3 tent =
                    tex2D(_MainTex, i.uv + float2(-t.x,  t.y)).rgb * 1.0 +
                    tex2D(_MainTex, i.uv + float2( 0.0,  t.y)).rgb * 2.0 +
                    tex2D(_MainTex, i.uv + float2( t.x,  t.y)).rgb * 1.0 +
                    tex2D(_MainTex, i.uv + float2(-t.x,  0.0)).rgb * 2.0 +
                    tex2D(_MainTex, i.uv                      ).rgb * 4.0 +
                    tex2D(_MainTex, i.uv + float2( t.x,  0.0)).rgb * 2.0 +
                    tex2D(_MainTex, i.uv + float2(-t.x, -t.y)).rgb * 1.0 +
                    tex2D(_MainTex, i.uv + float2( 0.0, -t.y)).rgb * 2.0 +
                    tex2D(_MainTex, i.uv + float2( t.x, -t.y)).rgb * 1.0;
                tent *= (1.0 / 16.0);

                if (_Anamorphic > 0.001)
                {
                    float3 streak =
                        tex2Dlod(_MainTex, float4(i.uv + float2(-5.0 * t.x, 0.0), 0.0, 0.0)).rgb * 0.15 +
                        tex2Dlod(_MainTex, float4(i.uv + float2(-2.5 * t.x, 0.0), 0.0, 0.0)).rgb * 0.35 +
                        tex2Dlod(_MainTex, float4(i.uv + float2( 2.5 * t.x, 0.0), 0.0, 0.0)).rgb * 0.35 +
                        tex2Dlod(_MainTex, float4(i.uv + float2( 5.0 * t.x, 0.0), 0.0, 0.0)).rgb * 0.15;
                    tent = lerp(tent, streak, saturate(_Anamorphic));
                }

                float2 blendUv = i.uv;
                #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0.0)
                    blendUv.y = 1.0 - blendUv.y;
                #endif
                float3 finer = max(tex2D(_BlendTex, blendUv).rgb, 0.0);
                return float4(lerp(finer, max(tent, 0.0), saturate(_Scatter)), 1.0);
            }
            ENDCG
        }

        // Pass 3: Composite (SSAO + Ray-Marched SSR + Volumetric God Rays + Bloom + Anamorphic/Chromatic Lens + ACES)
        // Zero-history single-frame pass with full NaN/depth-missing guards so Low/Med/High/Ultra/Cinematic never black-screen.
        Pass
        {
            Name "Composite"
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _BloomTex;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float4 _MainTex_TexelSize;
            float4 _BloomTex_TexelSize;
            float _BloomIntensity;
            float _Anamorphic;
            float _ToneStrength;
            float _Saturation;
            float _Vignette;
            float _SsrStrength;
            float _SsaoStrength;
            float _GodRayStrength;
            float _ChromaticStrength;
            float4 _SunScreenPos;

            float3 SafeColor(float3 c)
            {
                c = clamp(c, 0.0, 32.0);
                return (c.r == c.r && c.g == c.g && c.b == c.b) ? c : float3(0.0, 0.0, 0.0);
            }

            float SampleLinear01DepthSafe(float2 uv)
            {
                float raw = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(saturate(uv), 0.0, 0.0));
                float d = Linear01Depth(raw);
                return (d == d) ? saturate(d) : 1.0;
            }

            float4 frag(v2f_img i) : SV_Target
            {
                float2 dCenter = i.uv - 0.5;
                float r2 = dot(dCenter, dCenter) * 4.0;
                float edge = smoothstep(0.45, 1.85, r2);

                // Scene sample + optional subtle edge chromatic dispersion
                float3 scene;
                if (_ChromaticStrength > 1e-5)
                {
                    float2 caOff = dCenter * (edge * _ChromaticStrength);
                    float rCh = tex2D(_MainTex, saturate(i.uv + caOff)).r;
                    float gCh = tex2D(_MainTex, i.uv).g;
                    float bCh = tex2D(_MainTex, saturate(i.uv - caOff)).b;
                    scene = SafeColor(float3(rCh, gCh, bCh));
                }
                else
                {
                    scene = SafeColor(tex2D(_MainTex, i.uv).rgb);
                }

                float2 auxUv = i.uv;
                float uvFlip = 1.0;
                #if UNITY_UV_STARTS_AT_TOP
                if (_MainTex_TexelSize.y < 0.0)
                {
                    auxUv.y = 1.0 - auxUv.y;
                    uvFlip = -1.0;
                }
                #endif

                float2 texel = abs(_MainTex_TexelSize.xy);
                bool needDepth = (_SsaoStrength > 0.001) || (_SsrStrength > 0.001) || (_GodRayStrength > 0.001);
                float centerDepth = needDepth ? SampleLinear01DepthSafe(auxUv) : 1.0;
                bool validGeomDepth = (centerDepth > 0.0002) && (centerDepth < 0.995);

                // 1) 8-Tap Poisson-Disk Depth Ambient Occlusion (SSAO)
                if (_SsaoStrength > 0.001 && validGeomDepth && centerDepth < 0.96)
                {
                    static const float2 poisson[8] =
                    {
                        float2(-0.613392,  0.617481),
                        float2( 0.751946,  0.453352),
                        float2(-0.840144, -0.073580),
                        float2( 0.170019, -0.040254),
                        float2(-0.299417,  0.791925),
                        float2( 0.645680, -0.493210),
                        float2(-0.651784, -0.717887),
                        float2( 0.142429,  0.549328)
                    };
                    float radiusPx = lerp(11.0, 3.0, saturate(centerDepth * 6.0));
                    float2 scale = texel * radiusPx;
                    float bias = 0.00035 + centerDepth * 0.0018;
                    float maxRange = 0.006 + centerDepth * 0.035;
                    float occ = 0.0;
                    [unroll]
                    for (int k = 0; k < 8; k++)
                    {
                        float sd = SampleLinear01DepthSafe(auxUv + poisson[k] * scale);
                        float diff = centerDepth - sd;
                        float rangeW = smoothstep(maxRange, 0.0, abs(diff));
                        occ += step(bias, diff) * rangeW;
                    }
                    float ao = 1.0 - saturate((occ * 0.125) * _SsaoStrength * 1.35);
                    scene *= max(ao, 0.48);
                }

                // 2) 10-Step Depth-Aware Screen-Space Ray-Marched Reflections (SSR)
                if (_SsrStrength > 0.001 && validGeomDepth && centerDepth > 0.0004 && centerDepth < 0.35)
                {
                    float surfLuma = dot(scene, float3(0.2126, 0.7152, 0.0722));
                    float surfMask = smoothstep(0.03, 0.22, surfLuma) * (1.0 - smoothstep(0.18, 0.35, centerDepth));
                    if (surfMask > 0.01)
                    {
                        float dL = SampleLinear01DepthSafe(auxUv - float2(texel.x * 2.0, 0.0));
                        float dR = SampleLinear01DepthSafe(auxUv + float2(texel.x * 2.0, 0.0));
                        float dD = SampleLinear01DepthSafe(auxUv - float2(0.0, texel.y * 2.0));
                        float dU = SampleLinear01DepthSafe(auxUv + float2(0.0, texel.y * 2.0));
                        float3 n = float3((dL - dR) * 180.0, (dD - dU) * 180.0, 1.0);
                        n /= max(length(n), 1e-4);

                        float3 viewDir = normalize(float3(dCenter * 1.4, -1.0));
                        float ndotv = saturate(dot(n, -viewDir));
                        float fresnel = lerp(0.18, 1.0, pow(1.0 - ndotv, 3.0));

                        float3 refl = reflect(viewDir, n);
                        float2 stepUv = clamp(refl.xy, -1.0, 1.0) * 0.022;
                        if (dot(stepUv, stepUv) < 1e-7)
                            stepUv = float2(0.0, 0.018);

                        float3 ssrCol = float3(0.0, 0.0, 0.0);
                        float ssrHit = 0.0;
                        float thickness = 0.012 + centerDepth * 0.06;
                        for (int s = 1; s <= 10; s++)
                        {
                            float2 uvS = i.uv + stepUv * s;
                            if (uvS.x <= 0.01 || uvS.x >= 0.99 || uvS.y <= 0.01 || uvS.y >= 0.99)
                                break;
                            float2 dUvS = auxUv + float2(stepUv.x, uvFlip * stepUv.y) * s;
                            float hitD = SampleLinear01DepthSafe(dUvS);
                            float rayD = centerDepth + refl.z * (0.0025 * s);
                            float delta = rayD - hitD;
                            if (hitD > 0.0002 && delta > 0.0001 && delta < thickness)
                            {
                                float3 sampleC = SafeColor(tex2Dlod(_MainTex, float4(uvS, 0.0, 0.0)).rgb);
                                float ef = saturate(min(min(uvS.x, 1.0 - uvS.x), min(uvS.y, 1.0 - uvS.y)) * 8.0);
                                float stepFade = 1.0 - (s * (1.0 / 11.0));
                                ssrCol = sampleC * (ef * stepFade);
                                ssrHit = 1.0;
                                break;
                            }
                        }
                        scene += ssrCol * (saturate(_SsrStrength * fresnel * surfMask * 0.55) * ssrHit);
                    }
                }

                // 3) Bloom + Horizontal Anamorphic Lens Flare
                float3 bloom = SafeColor(tex2D(_BloomTex, auxUv).rgb) * max(_BloomIntensity, 0.0);
                if (_Anamorphic > 0.001)
                {
                    float bx = max(abs(_BloomTex_TexelSize.x), texel.x * 2.0);
                    float3 ana =
                        SafeColor(tex2Dlod(_BloomTex, float4(saturate(auxUv + float2(-9.0 * bx, 0.0)), 0.0, 0.0)).rgb) * 0.16 +
                        SafeColor(tex2Dlod(_BloomTex, float4(saturate(auxUv + float2(-4.0 * bx, 0.0)), 0.0, 0.0)).rgb) * 0.34 +
                        SafeColor(tex2Dlod(_BloomTex, float4(saturate(auxUv + float2( 4.0 * bx, 0.0)), 0.0, 0.0)).rgb) * 0.34 +
                        SafeColor(tex2Dlod(_BloomTex, float4(saturate(auxUv + float2( 9.0 * bx, 0.0)), 0.0, 0.0)).rgb) * 0.16;
                    bloom += ana * float3(0.78, 0.94, 1.15) * (saturate(_Anamorphic) * 0.24);
                }

                // 4) 12-Tap Radial Volumetric Light Shafts (God Rays)
                float3 godRays = float3(0.0, 0.0, 0.0);
                if (_GodRayStrength > 0.001 && _SunScreenPos.z > 0.001)
                {
                    float2 rayOrigin = _SunScreenPos.xy;
                    float2 deltaUv = (auxUv - rayOrigin) * (0.72 / 12.0);
                    float dLen = length(deltaUv);
                    if (dLen > 0.045)
                        deltaUv *= (0.045 / max(dLen, 1e-4));

                    float2 sampleUv = auxUv;
                    float decay = 1.0;
                    float3 accum = float3(0.0, 0.0, 0.0);
                    [unroll]
                    for (int g = 0; g < 12; g++)
                    {
                        sampleUv -= deltaUv;
                        float2 clampedUv = saturate(sampleUv);
                        float3 bTap = SafeColor(tex2Dlod(_BloomTex, float4(clampedUv, 0.0, 0.0)).rgb);
                        float vis = 1.0;
                        if (validGeomDepth)
                        {
                            float sd = SampleLinear01DepthSafe(clampedUv);
                            vis = lerp(0.35, 1.0, smoothstep(0.04, 0.35, sd));
                        }
                        accum += bTap * (decay * vis);
                        decay *= 0.87;
                    }
                    godRays = SafeColor(accum * (1.0 / 12.0)) * (_GodRayStrength * _SunScreenPos.z);
                }

                float3 hdr = SafeColor(scene + bloom + godRays);

                // Gamma -> Linear -> ACES Narkowicz -> Gamma -> Smooth blend with saturate(hdr)
                float3 lin = pow(max(hdr, 1e-6), 2.2) * step(1e-6, hdr);
                float3 aces = (lin * (2.51 * lin + 0.03)) / max(lin * (2.43 * lin + 0.59) + 0.14, 1e-5);
                float3 mapped = saturate(aces);
                float3 mappedGamma = pow(max(mapped, 1e-6), 1.0 / 2.2) * step(1e-6, mapped);
                float3 color = lerp(saturate(hdr), mappedGamma, saturate(_ToneStrength));

                // Micro-contrast / saturation punch
                float luma = dot(color, float3(0.2126, 0.7152, 0.0722));
                color = lerp(float3(luma, luma, luma), color, _Saturation);

                // Soft elliptical corner-only vignette (never darkens center)
                color *= 1.0 - edge * saturate(_Vignette);

                return float4(saturate(SafeColor(color)), 1.0);
            }
            ENDCG
        }
    }

    Fallback Off
}

Shader "Drifty/ArcadeSkybox"
{
    Properties
    {
        [Header(Sky Gradient)]
        _TopColor ("Top Sky Color", Color) = (0.11, 0.45, 0.92, 1)
        _MidColor ("Mid Sky Color", Color) = (0.36, 0.76, 0.98, 1)
        _HorizonColor ("Horizon Color", Color) = (0.85, 0.95, 1.0, 1)
        _GroundColor ("Ground Color", Color) = (0.24, 0.34, 0.48, 1)
        _SkyMidPoint ("Mid Sky Height", Range(0.05, 0.8)) = 0.35
        _HorizonExponent ("Horizon Sharpness", Range(0.2, 8.0)) = 1.6
        _GroundExponent ("Ground Falloff", Range(0.2, 8.0)) = 2.5

        [Header(Stylized Sun)]
        [HDR] _SunColor ("Sun Color", Color) = (1.0, 0.96, 0.82, 1)
        _SunSize ("Sun Disc Size", Range(0.005, 0.25)) = 0.045
        _SunSoftness ("Sun Edge Softness", Range(0.001, 0.15)) = 0.015
        _SunHaloIntensity ("Sun Halo Intensity", Range(0.0, 2.0)) = 0.35
        _SunHaloPower ("Sun Halo Tightness", Range(1.0, 64.0)) = 12.0

        [Header(Cartoony Fake Clouds)]
        _CloudColor ("Cloud Lit Color", Color) = (1.0, 1.0, 1.0, 1)
        _CloudShadowColor ("Cloud Shadow Color", Color) = (0.72, 0.86, 0.98, 1)
        _CloudScale ("Cloud Scale", Range(0.5, 8.0)) = 2.2
        _CloudCoverage ("Cloud Coverage Threshold", Range(0.25, 0.85)) = 0.56
        _CloudSoftness ("Cloud Edge Softness", Range(0.005, 0.2)) = 0.03
        _CloudSpeed ("Cloud Drift Speed", Range(0.0, 0.2)) = 0.025
        _CloudOpacity ("Cloud Opacity", Range(0.0, 1.0)) = 0.95
        _CloudDomeCurve ("Cloud Dome Curvature", Range(0.1, 1.0)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Background"
            "PreviewType" = "Skybox"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Off
        ZWrite Off

        Pass
        {
            Name "ArcadeSkybox"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fragment _ _DRIFTY_LOW_QUALITY

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                half3 viewDir : TEXCOORD0;
                half2 sunCosBounds : TEXCOORD1;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _MidColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                half _SkyMidPoint;
                half _HorizonExponent;
                half _GroundExponent;
                half4 _SunColor;
                half _SunSize;
                half _SunSoftness;
                half _SunHaloIntensity;
                half _SunHaloPower;
                half4 _CloudColor;
                half4 _CloudShadowColor;
                half _CloudScale;
                half _CloudCoverage;
                half _CloudSoftness;
                half _CloudSpeed;
                half _CloudOpacity;
                half _CloudDomeCurve;
            CBUFFER_END

            half Hash21(half2 p)
            {
                p = frac(p * half2(123.34h, 456.21h));
                p += dot(p, p + 45.32h);
                return frac(p.x * p.y);
            }

            half ValueNoise(half2 p)
            {
                half2 i = floor(p);
                half2 f = frac(p);
                half2 u = f * f * (3.0h - 2.0h * f);

                half a = Hash21(i);
                half b = Hash21(i + half2(1.0h, 0.0h));
                half c = Hash21(i + half2(0.0h, 1.0h));
                half d = Hash21(i + half2(1.0h, 1.0h));

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // 2-octave puffy cartoony FBM (8 hashes instead of 24)
            half CloudFBM2(half2 p)
            {
                half v = 0.65h * ValueNoise(p);
                v += 0.35h * ValueNoise(p * 2.15h + half2(13.7h, 7.3h));
                return v;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.viewDir = (half3)input.positionOS.xyz;

                // Precompute sun cosine thresholds per-vertex so fragment avoids acos()
                output.sunCosBounds = half2(cos(_SunSize + _SunSoftness), cos(_SunSize));
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half3 dir = normalize(input.viewDir);
                half y = dir.y;

                // Sky gradient above horizon (Horizon -> Mid -> Top)
                half upT = saturate(y);
                half lowerT = pow(saturate(upT / max(_SkyMidPoint, 0.001h)), _HorizonExponent);
                half upperT = saturate((upT - _SkyMidPoint) / max(1.0h - _SkyMidPoint, 0.001h));

                half3 skyColor = lerp(_HorizonColor.rgb, _MidColor.rgb, lowerT);
                skyColor = lerp(skyColor, _TopColor.rgb, upperT);

                // Ground gradient below horizon
                half downT = pow(saturate(-y), _GroundExponent);
                half3 groundColor = lerp(_HorizonColor.rgb, _GroundColor.rgb, downT);

                half3 color = y >= 0.0h ? skyColor : groundColor;

                // Stylized arcade sun synced with main directional light (no acos)
                half3 sunDir = normalize((half3)_MainLightPosition.xyz);
                half sunDot = dot(dir, sunDir);

                half sunMask = smoothstep(input.sunCosBounds.x, input.sunCosBounds.y, sunDot);
                half halo = pow(saturate(sunDot), _SunHaloPower) * _SunHaloIntensity;

                half aboveHorizonMask = smoothstep(-0.04h, 0.04h, y);
                color += _SunColor.rgb * halo * aboveHorizonMask;
                color = lerp(color, _SunColor.rgb, sunMask * aboveHorizonMask);

                // Cartoony fake clouds above the horizon
                if (y > 0.02h && _CloudOpacity > 0.001h)
                {
                    half2 scroll = half2(_CloudSpeed, _CloudSpeed * 0.35h) * (half)_Time.y;
                    half2 cloudUV = (dir.xz / (y + _CloudDomeCurve)) * _CloudScale + scroll;

                    half density = CloudFBM2(cloudUV);
                    half cloudShape = smoothstep(_CloudCoverage, _CloudCoverage + _CloudSoftness, density);

                #if defined(_DRIFTY_LOW_QUALITY)
                    // Ultra-fast single-pass 2-tone cel shading (8 hashes total)
                    half litStep = smoothstep(_CloudCoverage + 0.04h, _CloudCoverage + 0.14h, density);
                #else
                    // Directional sun-lit cel shading using a single extra 1-octave tap (12 hashes total)
                    half2 lightOffset = normalize(sunDir.xz + half2(0.001h, 0.001h)) * 0.14h;
                    half shadowDensity = ValueNoise(cloudUV - lightOffset);
                    half litStep = smoothstep(-0.04h, 0.08h, density - shadowDensity * 0.85h);
                #endif

                    half3 cloudCol = lerp(_CloudShadowColor.rgb, _CloudColor.rgb, litStep);
                    half horizonFade = smoothstep(0.01h, 0.11h, y);
                    color = lerp(color, cloudCol, cloudShape * horizonFade * _CloudOpacity);
                }

                return half4(color, 1.0h);
            }
            ENDHLSL
        }
    }

    Fallback Off
}

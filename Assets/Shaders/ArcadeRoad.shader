Shader "Drifty/ArcadeRoad"
{
    Properties
    {
        [Header(Asphalt And Lanes)]
        _AsphaltColor ("Asphalt Color", Color) = (0.18, 0.20, 0.26, 1.0)
        _LaneShadeColor ("Inner Lane Tint", Color) = (0.23, 0.26, 0.33, 1.0)
        _SideWallColor ("Deck Side Wall Color", Color) = (0.90, 0.94, 0.99, 1.0)
        _UndersideColor ("Deck Underside Color", Color) = (0.14, 0.20, 0.32, 1.0)

        [Header(Arcade Road Markings)]
        _CenterLineColor ("Center Dash Color", Color) = (1.0, 0.84, 0.18, 1.0)
        _EdgeLineColor ("Edge Line Color", Color) = (0.96, 0.98, 1.0, 1.0)
        _CenterLineWidth ("Center Dash Width", Range(0.005, 0.06)) = 0.022
        _DashRatio ("Center Dash Fill Ratio", Range(0.1, 0.9)) = 0.52
        _EdgeLineOffset ("Edge Line Inset", Range(0.05, 0.2)) = 0.115
        _EdgeLineWidth ("Edge Line Width", Range(0.005, 0.05)) = 0.018

        [Header(Racing Curbs)]
        _CurbColorA ("Curb Stripe A (Red)", Color) = (0.95, 0.22, 0.22, 1.0)
        _CurbColorB ("Curb Stripe B (White)", Color) = (0.98, 0.98, 1.0, 1.0)
        _CurbStripeScale ("Curb Stripe Frequency", Range(0.5, 4.0)) = 1.5

        [Header(Toon Lighting)]
        _ShadowTint ("Shadow Tint", Color) = (0.48, 0.54, 0.72, 1.0)
        _ShadowThreshold ("Shadow Threshold", Range(-1.0, 1.0)) = 0.05
        _ShadowSmoothness ("Shadow Smoothness", Range(0.001, 0.5)) = 0.05
        _ShadowReceiveStrength ("Cast Shadow Strength", Range(0.0, 1.0)) = 0.85
        _AmbientStrength ("Ambient Influence", Range(0.0, 1.0)) = 0.25
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _AsphaltColor;
            half4 _LaneShadeColor;
            half4 _SideWallColor;
            half4 _UndersideColor;
            half4 _CenterLineColor;
            half4 _EdgeLineColor;
            half _CenterLineWidth;
            half _DashRatio;
            half _EdgeLineOffset;
            half _EdgeLineWidth;
            half4 _CurbColorA;
            half4 _CurbColorB;
            half _CurbStripeScale;
            half4 _ShadowTint;
            half _ShadowThreshold;
            half _ShadowSmoothness;
            half _ShadowReceiveStrength;
            half _AmbientStrength;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                float fogFactor : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                output.positionHCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = (half3)normInputs.normalWS;
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float u = input.uv.x;
                float v = input.uv.y;
                half3 baseCol;

                // UV.x channel encodes surface region with zero extra draw calls or textures:
                // [0..1]   = Road asphalt + markings
                // [1.5..2.5] = Raised arcade racing curbs (red/white alternating stripes)
                // [3.0..3.5] = Bright stylized deck side walls
                // [4.0+]     = Deep deck underside
                if (u <= 1.1)
                {
                    // Subtle lighter racing-line bands + crisp asphalt speed stripes
                    half distFromCenter = abs((half)u - 0.5h);
                    half laneBand = smoothstep(0.38h, 0.35h, distFromCenter) * smoothstep(0.05h, 0.08h, distFromCenter);
                    half asphaltBand = step(0.5h, frac((half)(v * 0.5h))) * 0.035h;
                    baseCol = lerp(_AsphaltColor.rgb, _LaneShadeColor.rgb, laneBand * 0.6h) + asphaltBand;

                    // Anti-aliased solid white track edge lines
                    half du = max((half)fwidth(u), 0.002h);
                    half leftEdge = 1.0h - smoothstep(_EdgeLineWidth - du, _EdgeLineWidth + du, abs((half)u - _EdgeLineOffset));
                    half rightEdge = 1.0h - smoothstep(_EdgeLineWidth - du, _EdgeLineWidth + du, abs((half)u - (1.0h - _EdgeLineOffset)));
                    half edgeMask = saturate(leftEdge + rightEdge);
                    baseCol = lerp(baseCol, _EdgeLineColor.rgb, edgeMask);

                    // Anti-aliased vibrant yellow dashed center line
                    half centerMask = 1.0h - smoothstep(_CenterLineWidth - du, _CenterLineWidth + du, distFromCenter);
                    half dashV = frac((half)v);
                    half dv = max((half)fwidth(v), 0.01h);
                    half dashMask = smoothstep(0.0h, dv, dashV) * (1.0h - smoothstep(_DashRatio - dv, _DashRatio + dv, dashV));
                    baseCol = lerp(baseCol, _CenterLineColor.rgb, centerMask * dashMask);
                }
                else if (u < 2.8)
                {
                    // Iconic alternating red/white racing curbs
                    half stripe = step(0.5h, frac((half)(v * _CurbStripeScale)));
                    baseCol = lerp(_CurbColorA.rgb, _CurbColorB.rgb, stripe);
                }
                else if (u < 3.8)
                {
                    baseCol = _SideWallColor.rgb;
                }
                else
                {
                    baseCol = _UndersideColor.rgb;
                }

                // Toon cel lighting + real-time cast shadows from the car
                half3 normalWS = normalize(input.normalWS);
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                half NdotL = dot(normalWS, (half3)mainLight.direction);
                half castShadow = lerp(1.0h, (half)mainLight.shadowAttenuation, _ShadowReceiveStrength);
                half diffuseStep = smoothstep(
                    _ShadowThreshold - _ShadowSmoothness,
                    _ShadowThreshold + _ShadowSmoothness,
                    NdotL * castShadow
                );

                half3 ambient = SampleSH(normalWS) * _AmbientStrength;
                half3 finalColor = lerp(baseCol * _ShadowTint.rgb, baseCol * (half3)mainLight.color, diffuseStep);
                finalColor += baseCol * ambient;

                finalColor = MixFog(finalColor, input.fogFactor);
                return half4(finalColor, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                output.positionCS = positionCS;
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 DepthOnlyFragment(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }

    Fallback Off
}

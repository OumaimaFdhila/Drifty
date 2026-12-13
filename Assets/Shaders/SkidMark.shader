Shader "Drifty/SkidMark"
{
    Properties
    {
        _BaseColor ("Skid Mark Color", Color) = (0.04, 0.04, 0.06, 0.72)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Offset -2, -2

        Pass
        {
            Name "SkidMark"

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                half4 color : COLOR;
                float fogFactor : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                float4 posCS = TransformObjectToHClip(input.positionOS.xyz);
                output.positionHCS = posCS;
                output.color = input.color * _BaseColor;
                output.fogFactor = ComputeFogFactor(posCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half3 col = MixFog(input.color.rgb, input.fogFactor);
                return half4(col, input.color.a);
            }
            ENDHLSL
        }
    }

    Fallback Off
}

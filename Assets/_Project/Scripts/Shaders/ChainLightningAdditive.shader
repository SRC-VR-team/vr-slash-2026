Shader "Kujiraza/ChainLightningAdditive"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Intensity("Intensity", Float) = 1
        _EdgeSoftness("Edge Softness", Range(0.02, 0.9)) = 0.36
        _PulseHead("Pulse Head", Float) = -1
        _PulseWidth("Pulse Width", Range(0.01, 0.5)) = 0.15
        _PulseStrength("Pulse Strength", Float) = 0
        _HotCore("Hot Core", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "ChainLightningForward"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Intensity;
                float _EdgeSoftness;
                float _PulseHead;
                float _PulseWidth;
                float _PulseStrength;
                float _HotCore;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color * _BaseColor;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float across = saturate(sin(input.uv.y * PI));
                float edgePower = lerp(0.55, 2.8, saturate(_EdgeSoftness));
                float lineMask = pow(across, edgePower);
                float lengthMask = smoothstep(0.0, 0.008, input.uv.x)
                    * (1.0 - smoothstep(0.992, 1.0, input.uv.x));

                half3 color = input.color.rgb * max(0.0, _Intensity);
                color += half3(1.0, 1.15, 1.4) * pow(across, 12.0)
                    * max(0.0, _Intensity) * _HotCore;
                half alpha = input.color.a * saturate(lineMask * lengthMask);

                float pulseDistance = abs(input.uv.x - _PulseHead);
                float pulseMask = 1.0 - smoothstep(
                    0.0,
                    max(_PulseWidth, 0.001),
                    pulseDistance
                );
                half pulse = (half)saturate(pulseMask * max(0.0, _PulseStrength));
                half3 pulseColor = half3(1.4, 1.7, 1.9);
                color += pulseColor * pulse;
                alpha = saturate(alpha + pulse * 0.18h);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}

Shader "Kujiraza/E4HitAdditive"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (1, 0.4, 0.05, 1)
        _Progress("Progress", Range(0, 1)) = 0.22
        [Enum(Flash,0,Sparks,1,Embers,2)] _Layer("Layer", Float) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 motion : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionHCS : SV_POSITION; float2 uv : TEXCOORD0; float age : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Progress;
                float _Layer;
            CBUFFER_END
            Varyings Vert(Attributes input)
            {
                Varyings output; UNITY_SETUP_INSTANCE_ID(input); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionOS = input.positionOS.xyz; output.age = _Progress;
                if (_Layer < 0.5) positionOS *= lerp(0.08, 1.15, smoothstep(0.0, 0.3, _Progress));
                else {
                    output.age = saturate((_Progress - input.motion.w) / max(0.001, 1.0 - input.motion.w));
                    positionOS += input.motion.xyz * output.age * (0.72 + 0.28 * input.uv.x);
                    positionOS.y -= (_Layer < 1.5 ? 0.16 : 0.28) * output.age * output.age;
                }
                output.positionHCS = TransformObjectToHClip(positionOS); output.uv = input.uv; return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float mask;
                if (_Layer < 0.5) {
                    float distanceFromCenter = length(input.uv * 2.0 - 1.0);
                    float hotCore = pow(saturate(1.0 - distanceFromCenter), 2.2);
                    float softGlow = pow(saturate(1.0 - distanceFromCenter), 0.45) * 0.15;
                    float life = (1.0 - smoothstep(0.04, 0.3, _Progress)) * smoothstep(0.0, 0.025, _Progress + 0.001);
                    mask = (hotCore + softGlow) * life;
                } else if (_Layer < 1.5) {
                    float across = pow(saturate(sin(input.uv.y * PI)), 0.65);
                    float taperedLength = smoothstep(0.0, 0.18, input.uv.x);
                    float life = smoothstep(0.0, 0.035, input.age) * (1.0 - smoothstep(0.26, 0.78, input.age));
                    mask = across * taperedLength * life;
                } else {
                    float across = pow(saturate(sin(input.uv.y * PI)), 1.4);
                    float taperedLength = smoothstep(0.0, 0.28, input.uv.x) * (1.0 - smoothstep(0.82, 1.0, input.uv.x));
                    float flicker = 0.72 + 0.28 * sin((input.age * 31.0 + input.uv.x * 7.0) * PI);
                    float life = smoothstep(0.0, 0.05, input.age) * (1.0 - smoothstep(0.56, 1.0, input.age));
                    mask = across * taperedLength * flicker * life;
                }
                return half4(_BaseColor.rgb, _BaseColor.a * saturate(mask));
            }
            ENDHLSL
        }
    }
}

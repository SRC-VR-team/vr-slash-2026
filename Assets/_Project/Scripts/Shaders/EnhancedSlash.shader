Shader "VR2026/Effects/EnhancedSlash"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Progress("Progress", Range(0, 1)) = 0.28
        [Enum(Glow,0,Blade,1,Core,2,Trail,3,Sparks,4)] _Layer("Layer", Float) = 1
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

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 motion : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float age : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Progress;
                float _Layer;
            CBUFFER_END

            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Noise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(cell), Hash(cell + float2(1, 0)), f.x),
                    lerp(Hash(cell + float2(0, 1)), Hash(cell + 1), f.x), f.y);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.age = _Progress - input.motion.z;
                if (_Layer > 3.5)
                    input.positionOS.xy += input.motion.xy * max(0, output.age);
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color * _BaseColor;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float u = input.uv.x;
                float v = input.uv.y;
                float mask;
                if (_Layer > 3.5)
                {
                    float tip = pow(saturate(sin(u * PI)), 0.65);
                    mask = saturate((tip - abs(v * 2 - 1)) * 4);
                    mask *= smoothstep(0, 0.025, input.age) * (1 - smoothstep(0.08, 0.55, input.age));
                }
                else
                {
                    float age = _Progress - u * 0.22;
                    float sweep = smoothstep(0, 0.035, age);
                    float fade = 1 - smoothstep(0.16, 0.72, age);
                    float ends = smoothstep(0, 0.06, u) * (1 - smoothstep(0.88, 1, u));
                    float across = saturate(sin(v * PI));
                    if (_Layer < 0.5)
                    {
                        mask = pow(across, 3) * 0.65;
                    }
                    else if (_Layer < 1.5)
                    {
                        // Stretch noise along the slash to cut long slivers into its inner edge.
                        float2 flow = float2(u * 19 - _Progress * 3.8 + v * 4.2, v * 5);
                        float grain = Noise(flow) * 0.7 + Noise(flow * 2.13) * 0.3;
                        float erosion = max(0, age - 0.16) * 1.25;
                        float field = v - 0.16 - grain * 0.76 - erosion;
                        mask = smoothstep(-0.025, 0.025, field) * (1 - smoothstep(0.86, 1, v));
                        mask *= 0.48 + 0.52 * Noise(float2(u * 17 - _Progress * 4, v * 23));
                    }
                    else
                    {
                        float streak = Noise(float2(u * 12 - _Progress * 3, v * 3));
                        float threshold = 0.12 + max(0, age - 0.24);
                        mask = pow(across, 0.7) * smoothstep(threshold, threshold + 0.3, streak);
                    }
                    mask *= sweep * fade * ends;
                }
                return half4(input.color.rgb, input.color.a * mask * (1 - smoothstep(0.9, 1, _Progress)));
            }
            ENDHLSL
        }
    }
}


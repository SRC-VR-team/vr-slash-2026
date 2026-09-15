Shader "Kujiraza/E7LaserAdditive"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Progress("Progress", Range(0, 1)) = 0
        _Seed("Play Seed", Float) = 0
        [Enum(Glow,0,Core,1,Muzzle,2,Endpoint,3)] _Layer("Layer", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "LaserForward"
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
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Progress;
                float _Layer;
                float _Seed;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float mask;
                half3 color = _BaseColor.rgb;
                if (_Layer < 1.5)
                {
                    float along = smoothstep(0, 0.018, input.uv.x)
                        * (1 - smoothstep(0.965, 1, input.uv.x));
                    float across = saturate(1 - abs(input.uv.y * 2 - 1));
                    float flow = 0.94 + 0.06 * sin(input.uv.x * 86 - _Progress * 42 + _Seed * 6.2831853);

                    if (_Layer < 0.5)
                    {
                        mask = pow(across, 2.15) * along * flow * 0.72;
                    }
                    else
                    {
                        float hotCenter = pow(across, 10);
                        mask = hotCenter * along * lerp(0.92, 1.08, flow);
                        color = lerp(_BaseColor.rgb * half3(0.68, 0.86, 1), half3(4, 4, 4), hotCenter);
                    }
                }
                else
                {
                    float2 p = input.uv * 2 - 1;
                    float radius = length(p);
                    float angle = atan2(p.y, p.x);
                    float rays = pow(saturate(0.5 + 0.5 * cos(angle * 8 + _Seed * 5)), 12);
                    float disc = 1 - smoothstep(0.12 + rays * 0.13, 1, radius);
                    float ring = 1 - smoothstep(0.32, 0.74, radius);
                    mask = disc * ring;

                    if (_Layer > 2.5)
                    {
                        mask *= 0.76;
                        color = lerp(_BaseColor.rgb, half3(3.4, 3.8, 4), saturate(1 - radius * 1.8));
                    }
                }

                return half4(color, _BaseColor.a * saturate(mask));
            }
            ENDHLSL
        }
    }
}

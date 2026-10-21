Shader "VR2026/Effects/ShotgunMuzzle"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Progress("Progress", Range(0, 1)) = 0.2
        _Seed("Shot Seed", Float) = 0
        [Enum(Glow,0,Flash,1,Flame,2,Sparks,3)] _Layer("Layer", Float) = 0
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
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 motion : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 detail : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Progress;
                float _Layer;
                float _Seed;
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
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(cell), Hash(cell + float2(1, 0)), f.x),
                    lerp(Hash(cell + float2(0, 1)), Hash(cell + 1), f.x), f.y);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float expansion = 1 - pow(1 - saturate(_Progress * 3), 3);
                if (_Layer < 1.5)
                    input.positionOS.xyz *= lerp(0.75, 1.0, expansion);
                else if (_Layer < 2.5)
                    input.positionOS.z *= lerp(0.65, 1, expansion);
                else
                    input.positionOS.xyz += input.motion.xyz * _Progress * (0.8 + input.motion.w * 1.1);
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                float3 viewDir = GetWorldSpaceNormalizeViewDir(TransformObjectToWorld(float3(0, 0, 0.2)));
                float facing = 1;
                if (_Layer < 2.5)
                {
                    // 銃の子にして撃つ側の視点から見ると、炎の帯が真横を向いてほとんど消える。
                    // 真後ろからでも炎が読めるよう、角度による減衰に下限を置く（#260）。
                    float edgeOn = abs(dot(TransformObjectToWorldNormal(input.normalOS), viewDir));
                    facing = lerp(0.6, 1.0, edgeOn);
                }
                output.detail = float3(facing, input.motion.w, _Progress);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float u = input.uv.x;
                float v = input.uv.y;
                float across = saturate(1 - abs(v * 2 - 1));
                float mask;
                half3 color = _BaseColor.rgb;
                if (_Layer < 0.5)
                {
                    float r = length(input.uv * 2 - 1);
                    mask = pow(saturate(1 - r), 3.2) * input.detail.x * input.detail.x;
                    mask *= 0.68;
                }
                else if (_Layer < 1.5)
                {
                    float2 p = input.uv * 2 - 1;
                    float angle = atan2(p.y, p.x);
                    float rays = pow(saturate(0.5 + 0.5 * cos(angle * 7 + _Seed * 6)), 9);
                    float radius = 0.18 + rays * 0.38;
                    float r = length(p);
                    mask = (1 - smoothstep(radius * 0.38, radius, r)) * input.detail.x * input.detail.x;
                    mask *= 0.78;
                    color *= lerp(half3(1, 0.38, 0.08), half3(1, 1, 1), 1 - smoothstep(0.025, 0.18, r));
                }
                else if (_Layer < 2.5)
                {
                    float phase = input.detail.y + _Seed * 3;
                    float bend = sin(u * 7 + phase) * u * 0.16;
                    // 銃口側を絞り、根元から先端へ広がるフレア形状にする。
                    float throat = lerp(0.28, 1, smoothstep(0, 0.42, u));
                    float radial = abs(v * 2 - 1 + bend) / throat;
                    float grain = Noise(float2(u * 5 - _Progress * 3, v * 6 + phase));
                    float breakup = Noise(float2(u * 11 - _Progress * 5, v * 13 + phase));
                    float width = (0.2 + sin(u * PI) * 0.46) * (1 - u);
                    float field = width - radial - (grain - 0.35) * 0.58 - breakup * u * 0.2;
                    field -= max(0, _Progress - 0.18) * (0.45 + grain * 0.5);
                    float aa = max(fwidth(field), 0.012);
                    mask = smoothstep(-aa, aa * 2, field);
                    mask *= (1 - smoothstep(0.72, 1, u)) * smoothstep(0, 0.07, u);
                    float filaments = Noise(float2(u * 3 - _Progress * 3, v * 14 + phase));
                    mask *= lerp(1, smoothstep(0.34, 0.52, filaments), smoothstep(0.1, 0.3, u));
                    float split = 0.5 + 0.5 * cos(v * PI * 10 + _Seed * 2.1 + u * 3.1);
                    mask *= lerp(1, smoothstep(0.1, 0.56, split), smoothstep(0.12, 0.8, u));
                    mask *= lerp(0.6, 1, breakup) * (0.12 + 0.58 * input.detail.x * input.detail.x);
                    float hot = saturate((1 - u * 1.3) * (1 - radial * 1.4));
                    color = lerp(_BaseColor.rgb * half3(1, 0.38, 0.1), half3(2.7, 1.45, 0.55), pow(hot, 1.7));
                }
                else
                {
                    mask = pow(saturate(sin(u * PI)), 0.6) * pow(across, 1.5);
                    mask *= 1 - smoothstep(0.35 + input.detail.y * 0.2, 0.7 + input.detail.y * 0.25, _Progress);
                    mask *= 1.15;
                    color = lerp(half3(1.6, 0.08, 0.015), half3(2.6, 0.22, 0.03), saturate(1 - _Progress * 1.5));
                }
                return half4(color, _BaseColor.a * mask);
            }
            ENDHLSL
        }
    }
}

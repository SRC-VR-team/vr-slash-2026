Shader "VR2026/Effects/GunExplosion"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Progress("Progress", Range(0, 1)) = 0
        _Seed("Burst Seed", Float) = 0
        [HideInInspector] _Gravity("Gravity", Vector) = (0, 0, 0, 0)
        [Enum(Glow,0,Fireball,1,Core,2,Sparks,3,Smoke,4)] _Layer("Layer", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend("Source Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend("Destination Blend", Float) = 1
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend [_SrcBlend] [_DstBlend]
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
                float2 uv : TEXCOORD0;
                float4 motion : TEXCOORD1;
                float4 planeData : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 detail : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Progress;
                float _Layer;
                float _Seed;
                float4 _Gravity;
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

                float travelT = saturate((_Progress - input.motion.w) / max(0.001, 1 - input.motion.w));
                float detailTravelT = travelT;
                if (_Layer > 2.5)
                {
                    if (_Layer < 3.5)
                    {
                        float sparkT = 1 - pow(1 - travelT, 2.1);
                        float3 sparkDirection = input.motion.xyz / max(length(input.motion.xyz), 0.001);
                        float3 arcAxis = cross(sparkDirection, float3(0, 1, 0));
                        if (length(arcAxis) < 0.01)
                            arcAxis = cross(sparkDirection, float3(1, 0, 0));
                        arcAxis = normalize(arcAxis);
                        float arcSeed = frac(sin(input.motion.w * 91.7 + dot(input.motion.xyz, float3(13.1, 7.3, 5.9))) * 43758.5453);
                        float arc = (arcSeed * 2 - 1) * (0.025 + arcSeed * 0.06);
                        float outwardT = sparkT * lerp(1.24, 1.12, travelT);
                        input.positionOS.xyz += input.motion.xyz * outwardT;
                        float sparkGravityT = smoothstep(0.58, 0.94, travelT);
                        input.positionOS.xyz += _Gravity.xyz * sparkGravityT * sparkT * sparkT * 0.08;
                        input.positionOS.xyz += arcAxis * arc * sin(input.uv.x * 3.14159265) * smoothstep(0, 0.22, travelT);
                        detailTravelT = sparkT;
                    }
                    else if (_Layer < 4.5)
                    {
                        float smokeRiseT = smoothstep(0.45, 0.85, travelT);
                        input.positionOS.xyz -= _Gravity.xyz * smokeRiseT * travelT * travelT * 0.16;
                    }
                }
                else
                {
                    float burst = 1 - pow(1 - saturate(_Progress * 3.2), 3);
                    input.positionOS.xyz *= lerp(0.52, 1, burst);
                }

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 planeNormalWS = TransformObjectToWorldNormal(input.planeData.xyz);
                float planeFacing = length(planeNormalWS) > 0.001
                    ? abs(dot(normalize(planeNormalWS), GetWorldSpaceNormalizeViewDir(positionWS)))
                    : 1;
                output.positionHCS = TransformWorldToHClip(positionWS);
                output.uv = input.uv;
                output.detail = float4(input.motion.w, detailTravelT, _Progress, planeFacing);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 p = input.uv * 2 - 1;
                float radius = length(p);
                float across = saturate(1 - abs(input.uv.y * 2 - 1));
                float seed = _Seed + input.detail.x * 7.13;
                float mask = 0;
                half3 color = _BaseColor.rgb;

                if (_Layer < 0.5)
                {
                    float glowNoise = lerp(0.78, 1.12, Noise(p * 3.4 + seed));
                    mask = pow(saturate(1 - radius), 2.1) * glowNoise;
                    float glowErosion = Noise(p * 5.1 + float2(seed * 0.43 + _Progress * 2.1, _Progress * 4.4));
                    float glowDissolve = smoothstep(_Progress - 0.72, _Progress + 0.12, glowErosion);
                    mask *= 0.76 * (1 - smoothstep(0.48, 0.96, _Progress)) * glowDissolve;
                    mask *= lerp(0.12, 1, smoothstep(0.55, 0.92, input.detail.w));
                }
                else if (_Layer < 1.5)
                {
                    float angle = atan2(p.y, p.x);
                    float flameNoise = Noise(p * 4.2 + float2(seed * 0.37 + _Progress * 2.4, _Progress * 3.8));
                    float lobes = 0.5 + 0.5 * cos(angle * 5.0 + seed * 3.7 + flameNoise * 2.8);
                    lobes = saturate(lobes * 0.72 + Noise(float2(angle * 1.6 + seed, _Progress * 2.2)) * 0.48);
                    float edge = 0.53 + lobes * 0.16 + flameNoise * 0.14;
                    float body = 1 - smoothstep(edge * 0.68, edge, radius);
                    float chunkA = 1 - smoothstep(0.12, 0.38, length(p - float2(-0.2 + _Progress * 0.05, 0.08)));
                    float chunkB = 1 - smoothstep(0.14, 0.34, length(p - float2(0.18, -0.13 + _Progress * 0.04)));
                    float chunkC = 1 - smoothstep(0.1, 0.28, length(p - float2(0.05, 0.2)));
                    mask = max(body, max(chunkA, max(chunkB, chunkC)) * 0.78);
                    mask *= smoothstep(0.02, 0.16, _Progress);
                    float dissolve = smoothstep(_Progress - 0.55, _Progress + 0.18, flameNoise);
                    mask *= dissolve * (1 - smoothstep(0.52, 0.98, _Progress));
                    float hot = pow(saturate(1 - radius * 1.25 + flameNoise * 0.18), 1.8);
                    color = lerp(_BaseColor.rgb * half3(1, 0.42, 0.08), half3(2.8, 1.4, 0.38), hot);
                    mask *= lerp(0.12, 1, smoothstep(0.55, 0.92, input.detail.w));
                }
                else if (_Layer < 2.5)
                {
                    mask = pow(saturate(1 - radius), 2.6);
                    mask *= 1 - smoothstep(0.15, 0.76, _Progress);
                    color = lerp(_BaseColor.rgb, half3(4.2, 3.25, 1.4), 1 - smoothstep(0.1, 0.42, radius));
                    mask *= lerp(0.12, 1, smoothstep(0.55, 0.92, input.detail.w));
                }
                else if (_Layer < 3.5)
                {
                    float sparkTravel = input.detail.y;
                    float sparkFlicker = lerp(0.72, 1.18,
                        Noise(float2(seed * 2.1 + _Progress * 8.0, input.uv.x * 3.0)));
                    float tailTaper = smoothstep(0.02, 0.2, input.uv.x);
                    float headGlow = smoothstep(0.56, 1, input.uv.x);
                    float headDot = exp(-pow((input.uv.x - 0.88) * 11.0, 2) - pow((input.uv.y - 0.5) * 8.0, 2));
                    mask = (pow(saturate(across), 1.25) * tailTaper + headDot * 0.9);
                    mask *= smoothstep(0.02, 0.12, sparkTravel);
                    mask *= 1 - smoothstep(0.58, 1, sparkTravel);
                    mask *= 1 - smoothstep(0.66, 0.98, _Progress);
                    mask *= sparkFlicker;
                    color = lerp(half3(2.15, 0.28, 0.018), half3(4.0, 2.25, 0.62),
                        saturate(1 - sparkTravel * 1.15 + headGlow * 0.35));
                }
                else if (_Layer < 4.5)
                {
                    float smokeNoise = Noise(p * 3.1 + float2(seed * 0.29 + _Progress * 1.8, _Progress * 2.4));
                    float billow = 1 - smoothstep(0.2 + smokeNoise * 0.12, 0.92, radius);
                    float wisps = smoothstep(0.34, 0.78, smokeNoise);
                    mask = billow * (0.72 + wisps * 0.42);
                    mask *= smoothstep(0.48, 0.58, _Progress);
                    mask *= 1 - smoothstep(0.72, 0.98, _Progress);
                    mask *= 0.64;
                    color = lerp(_BaseColor.rgb * 0.55, _BaseColor.rgb * 1.12, wisps);
                    mask *= lerp(0.12, 1, smoothstep(0.55, 0.92, input.detail.w));
                }

                return half4(color, _BaseColor.a * mask);
            }
            ENDHLSL
        }
    }
}

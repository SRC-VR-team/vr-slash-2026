Shader "VR2026/Effects/ChargeSlash"
{
    Properties
    {
        _Now("Now", Float) = 0.1
        _Life("Life", Float) = 0.32
        _Size("Size", Float) = 1
        _GlowColor("Glow Color", Color) = (1, 0.16, 0.02, 0.55)
        _SlashColor("Slash Color", Color) = (1, 0.45, 0.05, 1)
        _CoreColor("Core Color", Color) = (1, 0.93, 0.62, 1)
        _SparkColor("Spark Color", Color) = (1, 0.72, 0.25, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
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

            // uv1: x = slash slot, y = layer (0 glow, 1 slash, 2 core, 3 spark), z = seed, w = crescent delay in slash age
            // uv2: spark velocity (xyz) and emission delay (w) in normalized slash age
            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 slash : TEXCOORD1;
                float4 spark : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 data : TEXCOORD1; // x = slash age, y = layer, z = seed, w = spark age
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float _Now;
                float _Life;
                float _Size;
                // Per slot: local drop position (xyz) and drop time (w, negative when unused).
                float4 _Slash0;
                float4 _Slash1;
                float4 _Slash2;
                float4 _Slash3;
                float4 _Slash4;
                float4 _Slash5;
                float4 _Slash6;
                float4 _Slash7;
                half4 _GlowColor;
                half4 _SlashColor;
                half4 _CoreColor;
                half4 _SparkColor;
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

            float4 SlotData(float index)
            {
                float4 slots[8] = { _Slash0, _Slash1, _Slash2, _Slash3, _Slash4, _Slash5, _Slash6, _Slash7 };
                return slots[(int)(index + 0.5)];
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float4 slot = SlotData(input.slash.x);
                float slashAge = (_Now - slot.w) / max(_Life, 1e-4);
                float age = slashAge - input.slash.w;
                float3 position = input.positionOS.xyz;
                float sparkAge = 0;
                if (input.slash.y > 2.5)
                {
                    sparkAge = saturate((age - input.spark.w) / max(1 - input.spark.w, 1e-4));
                    position += input.spark.xyz * (1 - (1 - sparkAge) * (1 - sparkAge));
                }

                // The slash flares open quickly where it was dropped; the projectile, not the slash, does the travelling.
                float open = 1 - pow(1 - saturate(age), 3);
                position.xy *= lerp(0.72, 1.06, open);
                position = position * _Size + slot.xyz;

                // Collapse slashes that are not alive so they cost no fill rate.
                if (slot.w < -1 || age <= 0 || slashAge >= 1)
                    position = 0;

                output.positionHCS = TransformObjectToHClip(position);
                output.uv = input.uv;
                output.data = float4(age, input.slash.y, input.slash.z, sparkAge);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float u = input.uv.x;
                float v = input.uv.y;
                float age = input.data.x;
                float layer = input.data.y;
                float seed = input.data.z;
                half4 color;
                float mask;

                if (layer > 2.5)
                {
                    float tip = pow(saturate(sin(u * PI)), 0.6);
                    mask = saturate((tip - abs(v * 2 - 1)) * 4);
                    mask *= smoothstep(0, 0.04, input.data.w) * (1 - smoothstep(0.35, 1, input.data.w));
                    color = lerp(_CoreColor, _SparkColor, saturate(input.data.w * 1.6));
                }
                else
                {
                    // The tail of the crescent lags behind its head, then the whole slash burns out.
                    float local = age - (1 - u) * 0.2;
                    float sweep = smoothstep(0, 0.07, local);
                    float fade = 1 - smoothstep(0.32, 0.8, local);
                    float ends = smoothstep(0, 0.05, u) * (1 - smoothstep(0.9, 1, u));
                    float across = saturate(sin(v * PI));
                    float cooling = smoothstep(0.05, 0.55, age);

                    if (layer < 0.5)
                    {
                        mask = pow(across, 2.2) * (0.75 + 0.25 * Noise(float2(u * 6 + seed * 13, age * 3)));
                        color = lerp(_SlashColor, _GlowColor, cooling);
                    }
                    else if (layer < 1.5)
                    {
                        // Stretch noise along the slash so the inner edge breaks into burning slivers.
                        float2 flow = float2(u * 10 - age * 2.5 + v * 2.6 + seed * 7, v * 3);
                        float grain = Noise(flow) * 0.7 + Noise(flow * 2.17) * 0.3;
                        float erosion = max(0, age - 0.12) * 1.35;
                        float field = v - 0.1 - grain * 0.58 - erosion;
                        mask = smoothstep(-0.03, 0.03, field) * (1 - smoothstep(0.88, 1, v));
                        mask *= 0.7 + 0.3 * Noise(float2(u * 19 - age * 5 + seed * 3, v * 21));
                        // Vivid orange body; only the outer leading edge runs white-hot, and the tail cools to red first.
                        float hot = smoothstep(0.55, 0.95, v) * smoothstep(0.3, 0.9, u) * (1 - cooling);
                        color = lerp(_SlashColor, _CoreColor, hot);
                        color.rgb = lerp(color.rgb, _GlowColor.rgb, saturate(cooling * 0.8 + (1 - u) * 0.45));
                    }
                    else
                    {
                        float streak = Noise(float2(u * 14 - age * 4 + seed * 11, v * 2.5));
                        float threshold = 0.05 + max(0, age - 0.2) * 1.2;
                        mask = pow(across, 0.6) * smoothstep(threshold, threshold + 0.25, streak);
                        color = _CoreColor;
                    }
                    mask *= sweep * fade * ends;
                }

                return half4(color.rgb, color.a * mask);
            }
            ENDHLSL
        }
    }
}

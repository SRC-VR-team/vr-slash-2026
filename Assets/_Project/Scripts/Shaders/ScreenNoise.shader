Shader "VR2026/Effects/ScreenNoise"
{
    Properties
    {
        // 0 = 何も出ない / 1 = 視界全体がノイズで覆われる
        _Intensity("Intensity", Range(0, 1)) = 0
        _DarkColor("Dark Color", Color) = (0.08, 0.08, 0.08, 1)
        _LightColor("Light Color", Color) = (0.75, 0.75, 0.75, 1)
        _GrainScale("Grain Scale", Float) = 220
        _FrameRate("Frame Rate", Float) = 30
    }

    SubShader
    {
        // ★Overlay ＋ ZTest Always：手元の剣や UI より手前に必ず描く（視界そのものに乗るノイズ）。
        Tags { "Queue" = "Overlay" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ScreenNoise"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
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
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
                half4 _DarkColor;
                half4 _LightColor;
                float _GrainScale;
                float _FrameRate;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            // なめらかな値ノイズ。覆い方（どこから先に覆うか）のムラに使う。
            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1, 0));
                float c = Hash21(i + float2(0, 1));
                float d = Hash21(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionHCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float intensity = saturate(_Intensity);
                if (intensity <= 0.0)
                {
                    return 0;
                }

                // ★フレームを段階的に進める（毎フレーム変えると細かすぎて砂嵐に見えない）。
                // ★時間から作る値は必ず小さく保つ。_Time.y は遊んでいる間ずっと増え続けるので、
                //   そのままハッシュに入れると float の精度（約7桁）が足りなくなり、
                //   隣の粒が同じ値に潰れて、時間とともにノイズが粗くなっていく。
                float frame = fmod(floor(_Time.y * _FrameRate), 1024.0);
                float2 frameJitter = float2(Hash21(float2(frame, 1.7)), Hash21(float2(frame, 9.3))) * 64.0;
                float2 uv = input.uv;

                // 横に走る帯。帯ごとに少しずらし、強いほど本数が増える。
                float band = Hash21(float2(floor(uv.y * 48.0), frame));
                float bandOn = step(1.0 - intensity * 0.35, band);
                uv.x += (Hash21(float2(band, frame)) - 0.5) * 0.04 * bandOn;

                // 砂嵐の粒。
                float grain = Hash21(floor(uv * _GrainScale) + frameJitter);

                // 覆う順番：視界の端から中心へ、ムラを付けながら広がる。
                // ムラはゆっくり漂わせる。sin / cos なら値が ±1 に収まり、繰り返しの継ぎ目も出ない。
                float fromCenter = saturate(length(input.uv - 0.5) * 1.6);
                float2 drift = float2(sin(_Time.y * 0.7), cos(_Time.y * 0.53)) * 2.0;
                float blotch = ValueNoise(input.uv * 5.0 + drift);
                float order = blotch * 0.45 + (1.0 - fromCenter) * 0.55; // 小さいほど先に覆われる
                float cover = saturate((intensity * 1.3 - order) / 0.3);  // intensity = 1 で全面 1

                float alpha = saturate(cover + bandOn * intensity * 0.5);
                half3 color = lerp(_DarkColor.rgb, _LightColor.rgb, grain);
                color = lerp(color, _LightColor.rgb, bandOn * 0.5);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}

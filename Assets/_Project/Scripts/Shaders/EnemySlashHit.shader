Shader "VR2026/Effects/EnemySlashHit"
{
    Properties
    {
        _Progress("Progress", Range(0, 1)) = 0
        _LineHalfLength("Line Half Length (object units)", Float) = 1.45
        [HDR] _CoreColor("Core Color", Color) = (4.2, 2.9, 1.7, 1)
        [HDR] _GlowColor("Glow Color", Color) = (2.4, 0.62, 0.1, 1)
        [HDR] _SparkColor("Spark Color", Color) = (3.4, 1.75, 0.55, 1)
        [HDR] _EmberColor("Ember Color", Color) = (2.6, 0.95, 0.18, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "SlashHit"
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // 時間は 0.6 秒の基準尺で設計し、_duration を変えると全体が伸び縮みする。
            #define NOMINAL_DURATION 0.6
            #define SPARK_GRAVITY 3.0
            #define EMBER_GRAVITY 5.5

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 uv0 : TEXCOORD0;
                float4 motion : TEXCOORD1;
                float4 shape : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 corner : TEXCOORD0;
                nointerpolation float4 info : TEXCOORD1; // kind, seed, lifeFraction, intensity
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float _Progress;
                float _LineHalfLength;
                half4 _CoreColor;
                half4 _GlowColor;
                half4 _SparkColor;
                half4 _EmberColor;
            CBUFFER_END

            float SafeNormalizeOr(float3 v, float3 fallback, out float3 result)
            {
                float len2 = dot(v, v);
                result = len2 > 1e-10 ? v * rsqrt(len2) : fallback;
                return len2;
            }

            // 空気抵抗つきの移動距離（オブジェクト空間）。
            float3 Travel(float3 velocity, float drag, float age)
            {
                return velocity * ((1.0 - exp(-drag * age)) / drag);
            }

            Varyings Collapse(Varyings output, float3 centerWS)
            {
                output.positionHCS = TransformWorldToHClip(centerWS);
                output.info.w = 0.0;
                return output;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float2 corner = input.uv0.xy * 2.0 - 1.0;
                float kind = input.uv0.z;
                float seed = input.uv0.w;
                float t = _Progress * NOMINAL_DURATION;
                output.corner = corner;
                output.info = float4(kind, seed, 0.0, 1.0);

                float3 centerWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float objScale = length(TransformObjectToWorldDir(float3(1.0, 0.0, 0.0), false));
                float3 camRight = UNITY_MATRIX_V[0].xyz;
                float3 camUp = UNITY_MATRIX_V[1].xyz;
                float3 toCenter;
                SafeNormalizeOr(centerWS - GetCameraPositionWS(), -UNITY_MATRIX_V[2].xyz, toCenter);
                float3 positionWS = centerWS;

                if (kind < 0.5)
                {
                    // 閃光: カメラ正対の板。中心核・ハロー・もやはフラグメントで作る。
                    const float radius = 1.5;
                    positionWS += (camRight * corner.x + camUp * corner.y) * radius * objScale;
                }
                else if (kind < 2.5)
                {
                    // 斬撃方向 (+Y) の細い線。幅は視線と線の両方に直交する向きへ広げる。
                    float3 axis;
                    SafeNormalizeOr(TransformObjectToWorldDir(float3(0.0, 1.0, 0.0), false), camUp, axis);
                    float3 side;
                    SafeNormalizeOr(cross(axis, toCenter), camRight, side);
                    bool isCore = kind < 1.5;
                    float fade = smoothstep(0.03, isCore ? 0.26 : 0.17, t);
                    float halfWidth = isCore ? lerp(0.011, 0.005, fade) : lerp(0.075, 0.035, fade);
                    float halfLength = _LineHalfLength * lerp(0.8, 1.0, smoothstep(0.0, 0.05, t));
                    positionWS += axis * corner.y * halfLength * objScale;
                    positionWS += side * corner.x * halfWidth * objScale;
                    output.info.w = smoothstep(0.0, 0.008, t) * (1.0 - fade);
                }
                else
                {
                    float age = t - input.motion.w;
                    float life = input.shape.x;
                    if (age <= 0.0 || age >= life)
                        return Collapse(output, centerWS);

                    float lifeFraction = age / life;
                    float drag = input.shape.w;
                    float width = input.shape.y * objScale;
                    output.info.z = lifeFraction;

                    if (kind < 3.5)
                    {
                        // 火花の筋: 少し前の位置から現在位置までを帯にする。減速すると自然に短い粒になる。
                        float tailAge = max(0.0, age - input.shape.z);
                        float3 headWS = TransformObjectToWorld(Travel(input.motion.xyz, drag, age));
                        float3 tailWS = TransformObjectToWorld(Travel(input.motion.xyz, drag, tailAge));
                        headWS.y -= 0.5 * SPARK_GRAVITY * age * age * objScale;
                        tailWS.y -= 0.5 * SPARK_GRAVITY * tailAge * tailAge * objScale;
                        float3 dir;
                        SafeNormalizeOr(headWS - tailWS, camUp, dir);
                        float3 side;
                        SafeNormalizeOr(cross(dir, toCenter), camRight, side);
                        float along = input.uv0.y;
                        // 先端を少し伸ばして、止まりかけでも点として残す。
                        float3 p = lerp(tailWS, headWS + dir * width, along);
                        float taper = lerp(0.3, 1.0, along) * lerp(1.0, 0.6, lifeFraction);
                        positionWS = p + side * corner.x * width * taper;
                        output.info.w = smoothstep(0.0, 0.004, age) * (1.0 - smoothstep(0.5, 1.0, lifeFraction));
                    }
                    else
                    {
                        // 残り火: 漂って落ちる小さな粒。
                        float3 p = TransformObjectToWorld(Travel(input.motion.xyz, drag, age));
                        p.y -= 0.5 * EMBER_GRAVITY * age * age * objScale;
                        float shrink = lerp(1.0, 0.45, lifeFraction);
                        positionWS = p + (camRight * corner.x + camUp * corner.y) * width * shrink;
                        float twinkle = 0.45 + 0.55 * saturate(sin(seed * 61.0 + age * (38.0 + seed * 30.0)) * 0.5 + 0.5);
                        output.info.w = smoothstep(0.0, 0.03, age) * (1.0 - smoothstep(0.45, 1.0, lifeFraction)) * twinkle;
                    }
                }

                output.positionHCS = TransformWorldToHClip(positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float kind = input.info.x;
                float intensity = input.info.w;
                float2 c = input.corner;
                float t = _Progress * NOMINAL_DURATION;
                half3 color;

                if (kind < 0.5)
                {
                    float r = length(c);
                    float window = saturate(1.0 - r * r);
                    window *= window;
                    float onset = smoothstep(0.0, 0.01, t);
                    float decay = saturate((t - 0.035) / 0.17);
                    float flash = onset * exp(-max(0.0, t - 0.035) / 0.045);
                    float coreRadius = lerp(0.06, 0.03, decay);
                    float haloRadius = lerp(0.15, 0.08, decay);
                    float core = exp(-(r * r) / (coreRadius * coreRadius));
                    float halo = exp(-(r * r) / (haloRadius * haloRadius));
                    float haze = exp(-(r * r) / 0.12) * exp(-max(0.0, t - 0.015) / 0.025);
                    // ハローは白熱核に寄せた桃橙、外側のもやだけ橙にする。
                    half3 haloColor = lerp(_GlowColor.rgb, _CoreColor.rgb, 0.3);
                    color = (_CoreColor.rgb * core + haloColor * halo * 0.6 + _GlowColor.rgb * haze * 0.08) * flash * window;
                }
                else if (kind < 1.5)
                {
                    float across = saturate(1.0 - c.x * c.x);
                    across *= across;
                    float along = pow(saturate(1.0 - abs(c.y)), 0.8) * (0.45 + 0.55 * exp(-c.y * c.y * 10.0));
                    color = lerp(_GlowColor.rgb, _CoreColor.rgb, across) * across * along * intensity * 1.3;
                }
                else if (kind < 2.5)
                {
                    float across = exp(-c.x * c.x * 5.0) * saturate(1.0 - c.x * c.x);
                    float along = pow(saturate(1.0 - abs(c.y)), 1.4) * (0.35 + 0.65 * exp(-c.y * c.y * 6.0));
                    color = _GlowColor.rgb * across * along * intensity * 0.55;
                }
                else if (kind < 3.5)
                {
                    float across = saturate(1.0 - c.x * c.x);
                    float head = lerp(0.25, 1.0, input.corner.y * 0.5 + 0.5);
                    float cooling = saturate(input.info.z * 1.4);
                    half3 hot = lerp(_CoreColor.rgb, _SparkColor.rgb, saturate(input.info.z * 1.8));
                    color = lerp(hot, _EmberColor.rgb, cooling) * across * head * intensity;
                }
                else
                {
                    float r2 = dot(c, c);
                    float dotMask = saturate(1.0 - r2) * exp(-r2 * 3.0);
                    half3 hot = lerp(_SparkColor.rgb, _EmberColor.rgb, saturate(input.info.z * 1.5));
                    color = hot * dotMask * intensity;
                }

                return half4(max(color, 0.0), 0.0);
            }
            ENDHLSL
        }
    }
}

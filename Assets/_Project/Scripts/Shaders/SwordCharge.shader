Shader "VR2026/Effects/SwordCharge"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Progress("Progress", Range(0, 1)) = 0.5
        _Duration("Duration", Float) = 1
        _Size("Size", Float) = 0.48
        _Layer("Layer", Float) = 0
        _Seed("Cycle Seed", Float) = 0
        _Visibility("Visibility", Range(0, 1)) = 1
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

            // Every element is one quad. uv0 is the quad corner, uv1 holds four fixed per-element randoms.
            // Positions, directions and timing are derived here so each cycle gets new directions.
            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 random : TEXCOORD1;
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
                float _Duration;
                float _Size;
                float _Layer;
                float _Seed;
                float _Visibility;
            CBUFFER_END

            float3 Hash31(float p)
            {
                float3 p3 = frac(p * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.xxy + p3.yzz) * p3.zyx);
            }

            float3 SphereDirection(float2 u)
            {
                float z = u.x * 2 - 1;
                float r = sqrt(saturate(1 - z * z));
                float a = u.y * TWO_PI;
                return float3(r * cos(a), r * sin(a), z);
            }

            // Continuous emission: returns the current cycle's normalized age, or -1 when this slot
            // has no live element (born before Play, or too late to get close to the centre by the end).
            float CycleAge(float elapsed, float life, float phase, float duration, out float cycle, out float birth)
            {
                cycle = floor((elapsed + phase * life) / life);
                birth = cycle * life - phase * life;
                float age = (elapsed - birth) / life;
                bool alive = birth >= 0 && birth + life * 0.55 <= duration;
                return alive ? age : -1;
            }

            float4 RibbonToClip(float3 headOS, float3 tailOS, float width, float2 uv)
            {
                float3 cameraOS = TransformWorldToObject(GetCameraPositionWS());
                float3 axis = tailOS - headOS;
                float3 center = lerp(headOS, tailOS, uv.x);
                float3 side = cross(axis, cameraOS - center);
                float sideLength = length(side);
                side = sideLength > 1e-6 ? side / sideLength : float3(0, 1, 0);
                // Extend the head so a streak pointing at the camera still reads as a dot.
                float3 along = length(axis) > 1e-6 ? normalize(axis) : float3(0, 0, 0);
                float3 position = center + side * (uv.y * 2 - 1) * width - along * width * (1 - uv.x) * (1 - uv.x);
                return TransformObjectToHClip(position);
            }

            float4 BillboardToClip(float3 centerOS, float halfSize, float2 uv)
            {
                float3 scale = float3(length(UNITY_MATRIX_M._m00_m10_m20), length(UNITY_MATRIX_M._m01_m11_m21), length(UNITY_MATRIX_M._m02_m12_m22));
                float3 positionVS = TransformWorldToView(TransformObjectToWorld(centerOS));
                positionVS.xy += (uv * 2 - 1) * halfSize * max(scale.x, max(scale.y, scale.z));
                return TransformWViewToHClip(positionVS);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float progress = saturate(_Progress);
                float duration = max(_Duration, 0.05);
                float elapsed = progress * duration;
                float4 r = input.random;
                float seed = _Seed * 17.13;
                float alpha = 0;
                float heat = 0;

                if (_Layer < 0.5)
                {
                    // Dust: tiny soft points scattered through the whole charge volume, drawn inward.
                    float life = min(lerp(0.5, 0.8, r.y), duration * 0.8);
                    float cycle, birth;
                    float age = CycleAge(elapsed, life, r.x, duration, cycle, birth);
                    float3 h = Hash31(r.w * 911.7 + cycle * 7.31 + seed);
                    float density = lerp(0.35, 1, smoothstep(0, 0.45, birth / duration));
                    float3 start = SphereDirection(h.xy) * _Size * lerp(0.35, 0.95, sqrt(h.z));
                    float t = saturate(age);
                    float3 center = start * (1 - pow(t, 1.6) * 0.7);
                    float halfSize = _Size * lerp(0.018, 0.032, r.z) * (1 - t * 0.3);
                    output.positionHCS = BillboardToClip(center, halfSize, input.uv);
                    alpha = (age >= 0 && r.z < density) ? smoothstep(0, 0.15, age) * (1 - smoothstep(0.75, 1, age)) : 0;
                    heat = 0.75 + 0.25 * sin(elapsed * 23 + r.w * 40);
                }
                else if (_Layer < 1.5)
                {
                    // Rays: long thin streaks from a random point on a sphere toward the centre.
                    float life = min(lerp(0.3, 0.46, r.y), duration * 0.7);
                    float cycle, birth;
                    float age = CycleAge(elapsed, life, r.x, duration, cycle, birth);
                    float3 h = Hash31(r.w * 613.9 + cycle * 5.77 + seed);
                    float3 h2 = Hash31(h.x * 97.1 + h.z * 13.7 + r.z);
                    float density = lerp(0.35, 1, smoothstep(0, 0.4, birth / duration));
                    float3 direction = SphereDirection(h.xy);
                    float t = saturate(age);
                    // Heads stop at a small inner radius and fade there, so the centre stays open.
                    float startDistance = _Size * lerp(0.6, 1.1, h.z);
                    float head = lerp(startDistance, _Size * 0.1, pow(t, 1.7));
                    float streak = _Size * lerp(0.25, 0.6, h2.x) * (1 - t * 0.6);
                    float width = _Size * lerp(0.0035, 0.0065, h2.y);
                    output.positionHCS = RibbonToClip(direction * head, direction * (head + streak), width, input.uv);
                    alpha = (age >= 0 && h2.z < density) ? smoothstep(0, 0.18, age) * (1 - smoothstep(0.7, 1, age)) : 0;
                    alpha *= lerp(0.55, 1, r.z);
                }
                else
                {
                    // Sparks: small embers thrown out, slowed by drag and pulled down by world gravity.
                    float3 h = Hash31(r.w * 431.3 + seed);
                    float birth = r.y < 0.6 ? 0 : (r.y - 0.6) / 0.4 * 0.3 * duration;
                    float life = lerp(0.4, 0.95, r.z) * duration;
                    float t = max(0, elapsed - birth);
                    float age = t / max(life, 1e-3);
                    float3 up = TransformWorldToObjectDir(float3(0, 1, 0));
                    float3 direction = normalize(SphereDirection(h.xy) + up * 0.55);
                    float3 velocity0 = direction * _Size * lerp(1.3, 2.6, h.z);
                    float3 gravity = -up * _Size * 3.2;
                    const float drag = 1.8;
                    float decay = exp(-drag * t);
                    float3 offset = SphereDirection(h.yx) * _Size * 0.03;
                    float3 position = offset + velocity0 * (1 - decay) / drag + 0.5 * gravity * t * t;
                    float3 velocity = velocity0 * decay + gravity * t;
                    float speed = length(velocity);
                    float3 tail = position - (speed > 1e-5 ? velocity / speed : up) * max(speed * 0.12, _Size * 0.036);
                    float width = _Size * lerp(0.015, 0.027, r.x) * (1 - saturate(age) * 0.45);
                    output.positionHCS = RibbonToClip(position, tail, width, input.uv);
                    float flicker = 0.7 + 0.3 * sin(t * 55 + r.w * 70);
                    alpha = (elapsed >= birth && age < 1) ? smoothstep(0, 0.04, age) * (1 - smoothstep(0.55, 1, age)) * flicker : 0;
                    heat = 1 - saturate(age);
                }

                if (_Layer < 1.5)
                    alpha *= 1 - smoothstep(0.96, 1, progress);
                output.uv = input.uv;
                output.detail = float4(alpha * _Visibility, heat, r.w, 0);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float alpha = input.detail.x;
                if (alpha <= 0)
                    discard;

                float heat = input.detail.y;
                half3 color = _BaseColor.rgb;
                float mask;

                if (_Layer < 0.5)
                {
                    float2 p = input.uv * 2 - 1;
                    float d2 = dot(p, p);
                    // Pin-point core with a soft halo, so each mote reads as a tiny glowing point.
                    float core = exp(-d2 * 80);
                    float halo = exp(-d2 * 5) * 0.7;
                    mask = (core * 1.6 + halo) * saturate(1 - d2) * heat;
                    color = lerp(color, half3(2.6, 2.55, 2.4), core);
                }
                else if (_Layer < 1.5)
                {
                    float across = 1 - abs(input.uv.y * 2 - 1);
                    float along = input.uv.x;
                    float taper = pow(saturate(sin(along * PI * 0.5 + 0.25)), 0.6) * (1 - smoothstep(0.55, 1, along));
                    mask = across * across * taper * lerp(1.15, 0.6, along);
                    color = lerp(color, half3(2.6, 2.6, 2.5), across * across * (1 - along));
                }
                else
                {
                    float across = 1 - abs(input.uv.y * 2 - 1);
                    float along = input.uv.x;
                    mask = across * across * lerp(1.25, 0.15, along) * smoothstep(1, 0.7, along);
                    half3 cool = half3(1.1, 0.2, 0.03);
                    color = lerp(cool, color, smoothstep(0.1, 0.75, heat));
                    color = lerp(color, half3(1.6, 1.35, 0.9), saturate((heat - 0.75) * 4) * (1 - along));
                }

                return half4(color, saturate(_BaseColor.a * alpha * mask));
            }
            ENDHLSL
        }
    }
}

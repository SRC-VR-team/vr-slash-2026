Shader "Kujiraza/EnemyHitAdditive"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (1, 0.4, 0.05, 1)
        _Progress("Progress", Range(0, 1)) = 0.22
        [Enum(Flash,0,Sparks,1,Embers,2,Explosion,3)] _Layer("Layer", Float) = 1
        _GravityOS("Gravity in Layer Space", Vector) = (0,-5,0,0)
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
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 motion : TEXCOORD1; float4 shape : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionHCS : SV_POSITION; float2 uv : TEXCOORD0; float age : TEXCOORD1; float seed : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _Progress;
                float _Layer;
                float4 _GravityOS;
            CBUFFER_END
            float Noise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p); f = f * f * (3 - 2 * f);
                float4 h = frac(sin(float4(dot(cell, float2(127.1,311.7)), dot(cell + float2(1,0), float2(127.1,311.7)),
                    dot(cell + float2(0,1), float2(127.1,311.7)), dot(cell + 1, float2(127.1,311.7)))) * 43758.5453);
                return lerp(lerp(h.x, h.y, f.x), lerp(h.z, h.w, f.x), f.y);
            }
            Varyings Vert(Attributes input)
            {
                Varyings output; UNITY_SETUP_INSTANCE_ID(input); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 positionOS = input.positionOS.xyz; output.age = _Progress; output.seed = input.shape.w;
                float3 cameraRight = UNITY_MATRIX_I_V._m00_m10_m20;
                float3 cameraUp = UNITY_MATRIX_I_V._m01_m11_m21;
                float3 positionWS;
                if (_Layer < 0.5) {
                    positionOS *= lerp(0.08, 1.15, smoothstep(0.0, 0.22, _Progress));
                    positionWS = TransformObjectToWorld(positionOS);
                } else if (_Layer < 2.5) {
                    float age = max(0, _Progress - input.motion.w);
                    output.age = age / input.shape.z;
                    // Each ribbon samples earlier points on the same ballistic path.
                    float trail = input.shape.x * lerp(1, 0.04, smoothstep(0.25, 0.9, output.age));
                    float t = max(0, age - (1 - input.uv.x) * trail);
                    positionOS = input.motion.xyz * t + 0.5 * _GravityOS.xyz * t * t;
                    positionWS = TransformObjectToWorld(positionOS);
                    float3 velocityWS = TransformObjectToWorldDir(input.motion.xyz + _GravityOS.xyz * t, false);
                    float3 view = GetWorldSpaceNormalizeViewDir(positionWS);
                    float3 side = cross(view, velocityWS);
                    side = dot(side, side) > 0.000001 ? normalize(side) : cameraRight;
                    float scale = length(TransformObjectToWorldDir(float3(1,0,0), false));
                    float width = input.shape.y * lerp(0.18, 1, input.uv.x) * lerp(1, 0.35, saturate(output.age));
                    positionWS += side * (input.uv.y * 2 - 1) * width * scale;
                } else {
                    output.age = max(0, _Progress - input.motion.w);
                    float expand = 1 - exp(-output.age * 17);
                    float3 center = input.motion.xyz * expand * 0.65;
                    center.y += output.age * 0.04;
                    float scale = length(TransformObjectToWorldDir(float3(1,0,0), false));
                    float size = input.shape.x * lerp(0.08, 1.04, expand);
                    positionWS = TransformObjectToWorld(center) + (cameraRight * positionOS.x + cameraUp * positionOS.y) * size * scale;
                }
                output.positionHCS = TransformWorldToHClip(positionWS); output.uv = input.uv; return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float mask;
                half3 color = _BaseColor.rgb;
                if (_Layer < 0.5) {
                    float distanceFromCenter = length(input.uv * 2.0 - 1.0);
                    float hotCore = pow(saturate(1.0 - distanceFromCenter), 2.2);
                    float softGlow = pow(saturate(1.0 - distanceFromCenter), 0.45) * 0.15;
                    float life = (1.0 - smoothstep(0.04, 0.3, _Progress)) * smoothstep(0.0, 0.025, _Progress + 0.001);
                    mask = (hotCore + softGlow) * life;
                } else if (_Layer < 1.5) {
                    float across = pow(saturate(sin(input.uv.y * PI)), 0.65);
                    float taperedLength = smoothstep(0.0, 0.18, input.uv.x);
                    float life = smoothstep(0.0, 0.035, input.age) * (1.0 - smoothstep(0.55, 1.0, input.age));
                    mask = across * taperedLength * life;
                    color = lerp(_BaseColor.rgb * half3(1, 2.5, 3), _BaseColor.rgb * half3(0.85, 0.85, 0.3), saturate(input.age));
                } else if (_Layer < 2.5) {
                    float across = pow(saturate(sin(input.uv.y * PI)), 1.4);
                    float taperedLength = smoothstep(0.0, 0.28, input.uv.x) * (1.0 - smoothstep(0.82, 1.0, input.uv.x));
                    float flicker = 0.72 + 0.28 * sin((input.age * 31.0 + input.uv.x * 7.0) * PI);
                    float life = smoothstep(0.0, 0.05, input.age) * (1.0 - smoothstep(0.56, 1.0, input.age));
                    mask = across * taperedLength * flicker * life;
                } else {
                    float2 p = input.uv * 2 - 1;
                    float turbulence = Noise(p * 3.2 + float2(input.seed, -input.age * 3));
                    float smallNoise = Noise(p * 8.5 + input.seed + input.age);
                    float density = 1 - length(p) + (turbulence - 0.5) * 0.55 + (smallNoise - 0.5) * 0.16;
                    float erosion = smoothstep(0.06, 0.28, input.age);
                    float body = smoothstep(erosion, erosion + 0.23, density);
                    float life = smoothstep(0, 0.025, input.age) * (1 - smoothstep(0.08, 0.30, input.age));
                    mask = body * life * 0.40;
                    float heat = saturate(density - input.age * 4);
                    color = lerp(half3(1.6, 0.12, 0.005), half3(2.8, 1.25, 0.12), heat);
                }
                mask *= 1 - step(1, _Progress);
                return half4(color, _BaseColor.a * saturate(mask));
            }
            ENDHLSL
        }
    }
}

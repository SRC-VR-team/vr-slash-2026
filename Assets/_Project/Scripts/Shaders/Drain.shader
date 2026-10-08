Shader "VR2026/Effects/Drain"
{
    Properties
    {
        _Progress("Progress", Range(0, 1)) = 0
        [HDR] _GlowColor("Glow Color", Color) = (0.9, 1.6, 0.25, 1)
        [HDR] _CoreColor("Core Color", Color) = (2.0, 2.0, 1.3, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Drain"
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // uv0: x=長さ方向(0=尾,1=先端) y=幅方向(-1..1)
            // uv1: 刃=周回軸xyz+緯度 / 葉片=飛散方向xyz
            // uv2: x=開始角 y=周回量(葉片は飛距離) z=開始遅延 w=寿命
            // uv3: x=半径 y=最大長 z=最大幅 w=種別(0=刃,1=葉片)
            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv0 : TEXCOORD0;
                float4 uv1 : TEXCOORD1;
                float4 uv2 : TEXCOORD2;
                float4 uv3 : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 strip : TEXCOORD0;
                float2 info : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float _Progress;
                half4 _GlowColor;
                half4 _CoreColor;
            CBUFFER_END

            static const float3 Center = float3(0.0, 0.25, 0.0);

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float along = input.uv0.x;
                float across = input.uv0.y;
                float life = max(input.uv2.w, 0.01);
                float u = (saturate(_Progress) - input.uv2.z) / life;
                float alive = step(0.0, u) * step(u, 1.0);
                u = saturate(u);
                float grow = min(smoothstep(0.0, 0.2, u), 1.0 - smoothstep(0.7, 1.0, u));

                float3 positionOS;
                float3 tangentOS;
                float width;
                if (input.uv3.w < 0.5)
                {
                    // 球面上を周回しながら、伸びて縮む三日月形の刃。
                    float3 axis = normalize(input.uv1.xyz);
                    float3 e1 = normalize(cross(axis, float3(0.0, 0.0, 1.0)));
                    float3 e2 = cross(axis, e1);
                    float lat = input.uv1.w;
                    float gather = 1.0 - pow(1.0 - saturate(u * 1.4), 3.0);
                    float radius = input.uv3.x * lerp(1.45, 1.0, gather);
                    float head = input.uv2.x + input.uv2.y * (1.0 - pow(1.0 - u, 1.6));
                    float arc = input.uv3.y * grow;
                    float angle = head - (1.0 - along) * arc;
                    float3 ring = cos(angle) * e1 + sin(angle) * e2;
                    positionOS = Center + radius * (cos(lat) * ring + sin(lat) * axis);
                    tangentOS = cos(angle) * e2 - sin(angle) * e1;
                    width = input.uv3.z * sin(PI * pow(abs(along), 0.75)) * (0.35 + 0.65 * grow);
                }
                else
                {
                    // 球の表面から外へ舞い上がる小さな葉片。
                    float3 dir = normalize(input.uv1.xyz);
                    float3 motion = normalize(dir + float3(0.0, 0.6, 0.0));
                    float travel = input.uv2.y * (1.0 - pow(1.0 - u, 2.0));
                    float3 headOS = Center + dir * input.uv3.x + motion * travel;
                    positionOS = headOS - motion * (1.0 - along) * input.uv3.y * grow;
                    tangentOS = motion;
                    width = input.uv3.z * sin(PI * along) * grow;
                }

                float3 positionWS = TransformObjectToWorld(positionOS);
                float3 tangentWS = normalize(TransformObjectToWorldDir(tangentOS));
                float3 viewWS = normalize(GetCameraPositionWS() - positionWS);
                float3 sideWS = cross(tangentWS, viewWS);
                float sideLength = length(sideWS);
                sideWS = sideLength > 1e-4 ? sideWS / sideLength : float3(0.0, 1.0, 0.0);
                float objectScale = length(TransformObjectToWorldDir(float3(1.0, 0.0, 0.0), false));
                positionWS += sideWS * across * width * objectScale * alive;

                output.positionHCS = TransformWorldToHClip(positionWS);
                output.strip = float2(along, across);
                output.info = float2(alive * (1.0 - smoothstep(0.8, 1.0, u)), input.uv3.w);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float along = input.strip.x;
                float center = 1.0 - abs(input.strip.y);
                float body = smoothstep(0.0, 0.55, center);
                float core = smoothstep(0.55, 1.0, center);
                float headBias = input.info.y > 0.5 ? 1.0 : lerp(0.2, 1.0, along * along);
                float hot = core * smoothstep(0.35, 0.95, along) * headBias;
                half3 fringe = _GlowColor.rgb * half3(0.25, 0.55, 0.3);
                half3 color = lerp(fringe, _GlowColor.rgb, body) * body * headBias + _CoreColor.rgb * hot;
                return half4(color * input.info.x, 0.0);
            }
            ENDHLSL
        }
    }
}

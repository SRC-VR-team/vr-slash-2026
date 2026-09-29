Shader "VR2026/Effects/HomingLaser"
{
    Properties
    {
        _GlowColor("Glow Color", Color) = (0.42, 0.36, 1, 1)
        _CoreColor("Core Color", Color) = (1, 1, 1, 1)
        _Width("Width", Float) = 0.035
        _HeadSize("Head Size", Float) = 0.09
        _Fade("Fade", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "HomingLaserForward"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // uv0.x : 尾0 → 先端1（リボン） / 四隅の横位置（先端フレア）
            // uv0.y : 幅方向 -1..1
            // uv0.z : 0 = リボン, 1 = 先端フレア
            // normal: リボンの進行方向（オブジェクト空間）
            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float4 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _GlowColor;
                half4 _CoreColor;
                float _Width;
                float _HeadSize;
                float _Fade;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 viewDir = GetCameraPositionWS() - positionWS;
                viewDir = viewDir * rsqrt(max(dot(viewDir, viewDir), 1e-8));

                if (input.uv.z < 0.5)
                {
                    // 幅は目ごとのカメラ位置に向けて広げる（ステレオでも両眼で正面を向く）。
                    float3 tangentWS = TransformObjectToWorldDir(input.normalOS, false);
                    float3 side = cross(tangentWS, viewDir);
                    float sideLength = length(side);
                    side = sideLength > 1e-5 ? side / sideLength : float3(0, 1, 0);
                    float along = saturate(input.uv.x);
                    float width = _Width * lerp(0.2, 1.0, along * along);
                    positionWS += side * (input.uv.y * width);
                }
                else
                {
                    float3 up = abs(viewDir.y) > 0.99 ? float3(1, 0, 0) : float3(0, 1, 0);
                    float3 right = normalize(cross(up, viewDir));
                    up = cross(viewDir, right);
                    positionWS += (right * input.uv.x + up * input.uv.y) * _HeadSize;
                }

                output.positionHCS = TransformWorldToHClip(positionWS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half3 color;
                if (input.uv.z < 0.5)
                {
                    half along = (half)saturate(input.uv.x);
                    half across = (half)saturate(1.0 - abs(input.uv.y));
                    half tail = smoothstep(0.0h, 0.75h, along);
                    half glow = across * across * tail;
                    half core = pow(across, 9.0h) * tail * tail;
                    color = _GlowColor.rgb * (glow * _GlowColor.a)
                        + _CoreColor.rgb * (core * _CoreColor.a);
                }
                else
                {
                    half radius = (half)length(input.uv.xy);
                    half falloff = saturate(1.0h - radius);
                    half glow = falloff * falloff;
                    half core = pow(falloff, 8.0h);
                    color = _GlowColor.rgb * (glow * _GlowColor.a * 0.7h)
                        + _CoreColor.rgb * (core * _CoreColor.a);
                }

                return half4(color * (half)saturate(_Fade), 1.0h);
            }
            ENDHLSL
        }
    }
}

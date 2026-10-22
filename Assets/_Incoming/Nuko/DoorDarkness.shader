// 扉の奥の暗がり（URP）
// 扉の開口部に Quad を置いて使う。Quad の奥にあるものとの距離に応じて暗くなる。
//   ・奥にモデルがある → 距離に応じたグラデーションで暗くなる
//   ・奥に何もない     → 真っ暗（遠すぎる扱い）
// 必要：URP Asset の「Depth Texture」をオン
Shader "Custom/DoorDarkness"
{
    Properties
    {
        _FogColor   ("Darkness Color", Color) = (0, 0, 0, 1)
        _Density    ("Density", Range(0, 5)) = 0.8
        _StartDist  ("Start Distance", Range(0, 5)) = 0
        _Curve      ("Curve", Range(0.2, 4)) = 1
        _MaxDark    ("Max Darkness", Range(0, 1)) = 1
        _EdgeFade   ("Edge Fade (UV)", Range(0, 0.5)) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType"="Transparent"
            "Queue"="Transparent"
            "RenderPipeline"="UniversalPipeline"
            "IgnoreProjector"="True"
        }

        Pass
        {
            Name "DoorDarkness"
            Tags { "LightMode"="UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _FogColor;
                float _Density;
                float _StartDist;
                float _Curve;
                half  _MaxDark;
                float _EdgeFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float  eyeDepth   : TEXCOORD2; // 板そのもののカメラ深度
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs p = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = p.positionCS;
                OUT.positionWS = p.positionWS;
                OUT.eyeDepth   = -p.positionVS.z;
                OUT.uv         = IN.uv;
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                // 板の奥にあるもののカメラ深度
                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                float  rawDepth = SampleSceneDepth(screenUV);
                float  sceneEye = LinearEyeDepth(rawDepth, _ZBufferParams);

                // 深度差 → 視線方向の実距離に変換（斜めから見ても正しい厚みになる）
                float distToSurface = length(IN.positionWS - GetCameraPositionWS());
                float behind = max(sceneEye - IN.eyeDepth, 0) * (distToSurface / max(IN.eyeDepth, 1e-4));

                // 距離 → 暗さ（指数フォグ）
                float d = max(behind - _StartDist, 0);
                float dark = 1 - exp(-_Density * d);
                dark = pow(saturate(dark), _Curve) * _MaxDark;

                // 枠の縁をふわっとさせたい場合
                if (_EdgeFade > 0)
                {
                    float2 e = smoothstep(0, _EdgeFade, IN.uv) * smoothstep(0, _EdgeFade, 1 - IN.uv);
                    dark *= e.x * e.y;
                }

                return half4(_FogColor.rgb, dark * _FogColor.a);
            }
            ENDHLSL
        }
    }
}

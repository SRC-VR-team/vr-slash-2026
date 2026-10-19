Shader "VR2026/Effects/CutSurface"
{
    // 切断面（MeshCut の断面サブメッシュ）用。斬った直後は赤熱し、冷えると黒曜石になる。
    // 進み具合 _Cooling（0 = 斬った瞬間 / 1 = 冷えきった）は CutSurfaceCooling が
    // MaterialPropertyBlock で破片ごとに渡す。マテリアル側の値は Inspector で見た目を確かめる用。
    Properties
    {
        _Cooling("Cooling (0 = hot, 1 = obsidian)", Range(0, 1)) = 0

        [Header(Heat)]
        [HDR] _CoreColor("Core Color", Color) = (8, 2.8, 0.3, 1)
        [HDR] _HotColor("Hot Color", Color) = (5, 1.2, 0.08, 1)
        [HDR] _EmberColor("Ember Color", Color) = (1.6, 0.12, 0.02, 1)
        _VeinScale("Vein Scale", Float) = 18
        _VeinSharpness("Vein Sharpness", Range(1, 8)) = 3
        _VeinLinger("Vein Linger", Range(0, 0.6)) = 0.35

        [Header(Obsidian)]
        _ObsidianColor("Obsidian Color", Color) = (0.012, 0.014, 0.024, 1)
        _SheenColor("Sheen Color (blue)", Color) = (0.16, 0.26, 0.48, 1)
        _SpecularPower("Specular Power", Range(8, 256)) = 96
        _SpecularStrength("Specular Strength", Range(0, 4)) = 1.6
        _RimPower("Rim Power", Range(1, 8)) = 3
        _RippleScale("Ripple Scale", Float) = 9
        _RippleStrength("Ripple Strength", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "CutSurface"
            Tags { "LightMode" = "UniversalForward" }
            // ★断面は MeshCut が実行時に作る面なので、巻き方向に頼らず両面描く（内側は破片の中に隠れる）。
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0; // MeshCut が断面に入れる「面に沿った2次元座標」
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float _Cooling;
                half4 _CoreColor;
                half4 _HotColor;
                half4 _EmberColor;
                float _VeinScale;
                float _VeinSharpness;
                float _VeinLinger;
                half4 _ObsidianColor;
                half4 _SheenColor;
                float _SpecularPower;
                float _SpecularStrength;
                float _RimPower;
                float _RippleScale;
                float _RippleStrength;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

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

            // 2オクターブだけ重ねる（Quest で重くしない）。
            float Fbm(float2 p)
            {
                return ValueNoise(p) * 0.65 + ValueNoise(p * 2.1 + 7.3) * 0.35;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionHCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            // 熱の色。h = 1 で明るい橙、0.5 前後で濃い橙、0 に近いほど暗い赤。
            // ★ポストプロセス（Tonemapping・Bloom）前提で HDR の強さを出している。1 を超えた分は
            //   Bloom でにじみ、Tonemapping で色の比率を保ったまま画面に収まる。
            //   ポストプロセスを切ったカメラでは 1 で切り捨てられて黄色〜白っぽく見えるので注意。
            half3 HeatColor(float h)
            {
                half3 c = lerp(_EmberColor.rgb, _HotColor.rgb, saturate(h * 2.0));
                return lerp(c, _CoreColor.rgb, saturate(h * 2.0 - 1.0));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float cooling = saturate(_Cooling);
                float3 n = normalize(input.normalWS);

                // --- 熱：割れ目（尾根状のノイズ）ほど熱が残り、面は先に冷える ---
                float vein = 1.0 - abs(Fbm(input.uv * _VeinScale) * 2.0 - 1.0); // 0..1、筋の中心で 1
                vein = pow(vein, _VeinSharpness);
                float heat = saturate(1.0 - cooling * (1.0 + _VeinLinger) + vein * _VeinLinger);
                heat *= heat; // 冷え始めは速く、残り火はゆっくり消える見え方にする
                half3 emission = HeatColor(heat) * heat;

                // --- 黒曜石：貝殻状の割れ口のような細かいうねりを法線に足す ---
                float2 rp = input.uv * _RippleScale;
                float r0 = Fbm(rp);
                float rx = Fbm(rp + float2(0.05, 0));
                float ry = Fbm(rp + float2(0, 0.05));
                float3 t = normalize(cross(n, abs(n.y) < 0.99 ? float3(0, 1, 0) : float3(1, 0, 0)));
                float3 b = cross(n, t);
                // 冷えるほど表面のうねりが見えてくる（溶けている間は滑らか）
                float ripple = _RippleStrength * cooling;
                n = normalize(n + (t * (rx - r0) + b * (ry - r0)) * (ripple / 0.05) * 0.15);

                // --- ライティング（メインライト＋環境光＋鋭いハイライト＋青い縁の光）---
                Light mainLight = GetMainLight();
                float3 v = normalize(GetWorldSpaceViewDir(input.positionWS));
                float3 h = normalize(mainLight.direction + v);
                float ndl = saturate(dot(n, mainLight.direction));
                float spec = pow(saturate(dot(n, h)), _SpecularPower) * _SpecularStrength;
                float rim = pow(1.0 - saturate(dot(n, v)), _RimPower);

                half3 ambient = SampleSH(n);
                half3 albedo = _ObsidianColor.rgb;
                half3 lit = albedo * (ambient + mainLight.color * ndl);

                // ハイライトと縁の光は青みを帯びる（黒曜石の光沢）。熱いうちは出さない。
                float gloss = smoothstep(0.3, 1.0, cooling);
                lit += (_SheenColor.rgb * spec * mainLight.color + _SheenColor.rgb * rim * 0.35) * gloss;

                return half4(lit + emission, 1.0);
            }
            ENDHLSL
        }
    }
}

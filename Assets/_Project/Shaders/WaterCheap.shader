// 水面（PC VR 向け・透明＋深度）。
//
// 前提（Unity 側の設定）:
//   ・URP アセット（PC_RPAsset）の Depth Texture を ON にする
//     → OFF だと SampleSceneDepth が常に同じ値を返し、深さの計算が全部 0 になる
//   ・マテリアルの Render Queue は Transparent（このシェーダーが指定済み）
//
// 設計の前提:
//   ・船と敵は波に乗らない（ShipMover / EnemyMotor は Y を自分で決める・#40 #44）
//     → 頂点波の振幅は小さく保つこと。大きくすると船が波を突き抜ける
//   ・水面は Y = 0（#40 の契約）
//
// ★ステレオ（Single Pass Instanced）対応は済んでいる。
//   UNITY_VERTEX_INPUT_INSTANCE_ID / UNITY_VERTEX_OUTPUT_STEREO の3点セットが無いと
//   「片目にしか映らない」「両目に同じ絵が出る」という壊れ方をする。ここは触らないこと。
Shader "VR2026/Water"
{
    Properties
    {
        [Header(Color)]
        _ShallowColor("浅い所の色", Color) = (0.20, 0.55, 0.60, 1)
        _DeepColor("深い所の色", Color) = (0.02, 0.10, 0.18, 1)
        _AbsorptionDepth("この深さでほぼ深い色になる（m）", Range(0.1, 30)) = 4.0


        [Header(Foam)]
        _FoamColor("泡の色", Color) = (1, 1, 1, 1)
        _FoamDepth("この深さより浅い所に泡（m）", Range(0, 3)) = 0.25
        _FoamWidth("泡の境界の幅（m）★狭いと線に見える", Range(0.02, 1)) = 0.15

        [Header(Wave)]
        _WaveAmplitude("波の高さ（m）★船は乗らないので小さく", Range(0, 0.3)) = 0.04
        _WaveScale("波の細かさ", Range(0.05, 2)) = 0.35
        _WaveSpeed("波の速さ", Range(0, 3)) = 0.6
        _NormalStrength("法線の強さ", Range(0, 4)) = 1.4

        [Header(Reflection)]
        _FresnelPower("フレネルの鋭さ", Range(0.5, 8)) = 3.0
        _SkyColor("浅い角度で見たときの色（空の代わり）", Color) = (0.55, 0.70, 0.85, 1)

        [Header(Specular)]
        _SpecColor2("ハイライトの色", Color) = (1, 1, 1, 1)
        _Smoothness("ハイライトの鋭さ", Range(8, 512)) = 180

        [Header(Debug)]
        [Toggle] _DebugDepth("水の厚みを白黒で表示（切り分け用）", Float) = 0
        _DebugDepthScale("その表示のスケール（m）", Range(0.5, 30)) = 10

        [Header(Ripple)]
        _RippleSpeed("波紋が広がる速さ（m/秒）", Range(0.5, 20)) = 4.0
        _RippleFrequency("波紋の細かさ", Range(0.5, 20)) = 6.0
        _RippleAmplitude("波紋の高さ（m）★船は乗らないので小さく", Range(0, 0.3)) = 0.03
        _RippleDecay("距離で弱まる度合い", Range(0, 2)) = 0.35
        _RippleLifetime("消えるまでの秒数", Range(0.2, 10)) = 3.0
        _RippleWidth("波の厚さ", Range(0.2, 0.7)) = 0.3
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
        }

        Pass
        {
            Name "WaterForward"
            Tags { "LightMode" = "UniversalForward" }

            // 透明にするので通常のアルファ合成。
            // ★ZWrite Off。水面が深度を書くと、後ろのものの深度が取れなくなる。
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            // ★_CameraDepthTexture と SampleSceneDepth() はここに入っている。
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 screenPos  : TEXCOORD1; // 深度テクスチャを引くための画面座標
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColor;
                float4 _DeepColor;
                float  _AbsorptionDepth;
                float4 _FoamColor;
                float  _FoamDepth;
                float  _FoamWidth;
                float  _WaveAmplitude;
                float  _WaveScale;
                float  _WaveSpeed;
                float  _NormalStrength;
                float  _FresnelPower;
                float4 _SkyColor;
                float4 _SpecColor2;
                float  _Smoothness;
                float  _RippleSpeed;
                float  _RippleFrequency;
                float  _RippleAmplitude;
                float  _RippleDecay;
                float  _RippleLifetime;
                float  _RippleWidth;
                float  _DebugDepth;
                float  _DebugDepthScale;
            CBUFFER_END

            // =================================================================
            // 波紋（プレイヤー・敵・攻撃が起こす円形波）
            //
            // ★配列は固定長。WaterRipples.MaxRipples と必ず同じ値にすること。
            //   片方だけ変えると、はみ出した分が無視されるかゴミを読む（エラーは出ない）。
            //
            // ★CBUFFER の外に置く。SetGlobalVectorArray で渡すグローバル変数なので、
            //   UnityPerMaterial（マテリアルごとの定数）には入れない。
            // =================================================================
            #define MAX_RIPPLES 16

            float4 _Ripples[MAX_RIPPLES];  // xy=ワールドXZ / z=発生時刻 / w=強さ
            float  _RippleCount;

            float3 Ripple(float2 p, float4 ripple, float now)
            {
                float age = now - ripple.z;
                if (age < 0 || age > _RippleLifetime) return float3(0, 0, 0);

                float2 v = p - ripple.xy;
                float  r = max(length(v), 0.001);
                float2 dir = v / r;                    // ★正規化

                float phase = r * _RippleFrequency - age * (_RippleSpeed * _RippleFrequency);

                float front = _RippleSpeed * age;
                float mask  = 1 - smoothstep(front - _RippleWidth, front, r);

                float amp = ripple.w * _RippleAmplitude
                        * exp(-r * _RippleDecay)     // 距離
                        * (1 - age / _RippleLifetime) // 時間（1/(1+age) でも可）
                        * mask;

                float s = -cos(phase) * amp * _RippleFrequency;
                return float3(sin(phase) * amp, s * dir.x, s * dir.y);
            }

            float3 AllRipples(float2 p, float now)
            {
                float3 allRipples = float3(0,0,0);
                for(int i = 0; i < MAX_RIPPLES; i++){
                    if(i >= (int)_RippleCount) break;
                    allRipples += Ripple(p, _Ripples[i], now);
                }
                return allRipples;
            }

            float3 WaveHeight(float2 p, float t)
            {
                float2 d = normalize(float2(1.0, 0.15));
                float phase = dot(p, d) + t;

                float h = sin(phase) * _WaveAmplitude;

                // 斜面 = 振幅 x 細かさ。位相に入っている _WaveScale とは別物で、
                // 位置で微分したときに出てくる分。Ripple() が _RippleFrequency を
                // 掛けているのと同じ理由。ここが無いと波長を変えても法線が動かない。
                float s = -cos(phase) * _WaveAmplitude * _WaveScale;

                return float3(h, s * d.x, s * d.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);

                // ★位相はワールド座標で決める。板がプレイヤーに追従しても模様が滑らない。
                float2 p = posWS.xz * _WaveScale;
                float t = _Time.y * _WaveSpeed;

                //   ヒント: posWS.y に WaveHeight(p, t) * _WaveAmplitude を足す
                //   ★振幅を上げすぎないこと（船が波を突き抜ける）
                float3 wave = WaveHeight(p,t) + AllRipples(posWS.xz,_Time.y);
                posWS.y += wave.x;

                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.screenPos = ComputeScreenPos(OUT.positionCS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 p = IN.positionWS.xz * _WaveScale;
                float t = _Time.y * _WaveSpeed;

                float3 wave = WaveHeight(p,t) + AllRipples(IN.positionWS.xz, _Time.y);

                // ---- 水の厚み（ここは配管。触らなくてよい）--------------------
                // 画面上のどこを描いているか（0〜1）
                float2 screenUV = IN.screenPos.xy / IN.screenPos.w;

                // 深度テクスチャ = 水より手前に描かれた「不透明なもの」までの距離
                float sceneEyeDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);

                // 水面自身までの距離（ComputeScreenPos の w がそれ）
                float surfaceEyeDepth = IN.screenPos.w;

                // ★この2つの差が「視線方向に見た水の厚み」になる。
                //   水底が近い（浅い）ほど 0 に近づく。
                float waterDepth = max(0.0, sceneEyeDepth - surfaceEyeDepth);
                // ---------------------------------------------------------------

                // 切り分け用。黒＝厚み 0（すぐ下に床がある）／白＝_DebugDepthScale 以上。
                if (_DebugDepth > 0.5)
                {
                    return half4(saturate(waterDepth / _DebugDepthScale).xxx, 1);
                }

                float3 normalWS = normalize(float3(wave.y * _NormalStrength, 1, wave.z * _NormalStrength));

                float3 viewWS = normalize(GetWorldSpaceViewDir(IN.positionWS));

                float fresnel = pow(saturate(1 - dot(normalWS, viewWS)), _FresnelPower);

                // ★メートルを 0〜1 に直した「深さ」。色と alpha の両方で同じ値を使う。
                //   別々に書くと、片方だけ直したときに色と透け方がずれる。
                float depth01 = min(waterDepth / _AbsorptionDepth, 1);

                half3 waterColor = lerp(_ShallowColor.rgb, _DeepColor.rgb, depth01);
                waterColor = lerp(waterColor, _SkyColor.rgb, fresnel);

                // 反射した ぶん（fresnel）＋ 残りが水中で吸収された ぶん
                half alpha = fresnel + (1 - fresnel) * depth01;

                // ★1 - smoothstep で向きを反転させる。
                //   smoothstep(a, b, x) は x が a 以下で 0、b 以上で 1 なので、
                //   そのままだと「深い所ほど泡」になってしまう。
                half foam = 1 - smoothstep(_FoamDepth - _FoamWidth, _FoamDepth, waterDepth);

                waterColor = lerp(waterColor, _FoamColor.rgb, foam);

                // 泡は不透明。水底が透けて見えないようにする。
                alpha = max(alpha, foam);
                // 太陽のきらめき
                Light mainLight = GetMainLight();
                float3 halfDir = normalize(mainLight.direction + viewWS);
                float spec = pow(saturate(dot(normalWS, halfDir)), _Smoothness);

                half3 color = waterColor + _SpecColor2.rgb * spec * mainLight.color;
                return half4(color, saturate(alpha));
            }
            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Unlit"
}

Shader "VR2026/Effects/GunExplosion"
{
    Properties
    {
        _BaseColor("Base Color", Color) = (1, 1, 1, 1)
        _Progress("Progress", Range(0, 1)) = 0
        _Seed("Burst Seed", Float) = 0
        [HideInInspector] _Gravity("Gravity", Vector) = (0, 0, 0, 0)
        [Enum(Glow,0,Fireball,1,Core,2,Sparks,3,Smoke,4)] _Layer("Layer", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend("Source Blend", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend("Destination Blend", Float) = 1
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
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
                // 火花: xyz=到達距離つきの方向, w=遅延。ビルボード: xyz=広がる方向, w=塊ごとの乱数。
                float4 motion : TEXCOORD1;
                // 火花: x=幅, y=寿命, z=乱数。ビルボード: x=半径, y=開始距離, z=終了距離, w=拡大率。
                float4 shape : TEXCOORD2;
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
                float _Layer;
                float _Seed;
                float4 _Gravity;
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
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(cell), Hash(cell + float2(1, 0)), f.x),
                    lerp(Hash(cell + float2(0, 1)), Hash(cell + 1), f.x), f.y);
            }

            // 2オクターブで塊全体の大きなうねりを作る。
            float Fbm2(float2 p)
            {
                return (Noise(p) * 0.5 + Noise(p * 2.03 + 17.1) * 0.25) / 0.75;
            }

            // 細部ノイズ。内側は低周波・低コントラストの1オクターブでぼかし、輪郭付近だけ3オクターブを重ねて負荷を抑える。
            float EdgeDetail(float2 p, float edgeWeight)
            {
                float value = 0.5;
                [branch]
                if (edgeWeight < 1)
                    value = lerp(0.5, Noise(p * 0.5 + 5.3), 0.55);
                [branch]
                if (edgeWeight > 0)
                {
                    float fine = (Noise(p) * 0.5 + Noise(p * 2.03 + 17.1) * 0.25 + Noise(p * 4.11 + 41.7) * 0.125) / 0.875;
                    value = lerp(value, fine, edgeWeight);
                }
                return value;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                if (_Layer > 2.5 && _Layer < 3.5)
                {
                    // 空気抵抗で減速する飛跡。先端と少し前の位置を結び、速いほど長く、減速すると点へ縮む。
                    const float drag = 3.6;
                    const float tailLag = 0.13;
                    float life = max(input.shape.y, 0.05);
                    float age = _Progress - input.motion.w;
                    float lifeT = age / life;
                    float headT = saturate(lifeT);
                    float tailT = saturate(lifeT - tailLag);
                    float dragScale = 1 / (1 - exp(-drag));
                    float headAge = headT * life;
                    float tailAge = tailT * life;
                    float3 headOS = input.positionOS.xyz + input.motion.xyz * (1 - exp(-drag * headT)) * dragScale
                        + _Gravity.xyz * headAge * headAge * 0.7;
                    float3 tailOS = input.positionOS.xyz + input.motion.xyz * (1 - exp(-drag * tailT)) * dragScale
                        + _Gravity.xyz * tailAge * tailAge * 0.7;

                    // 帯はワールド空間でカメラへ向け、どの角度からも線として見せる。
                    float worldScale = length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20));
                    float halfWidth = input.shape.x * worldScale;
                    float3 headWS = TransformObjectToWorld(headOS);
                    float3 tailWS = TransformObjectToWorld(tailOS);
                    float3 axisWS = headWS - tailWS;
                    float axisLength = length(axisWS);
                    float3 directionWS = TransformObjectToWorldDir(input.motion.xyz);
                    axisWS = axisLength > halfWidth * 0.1 ? axisWS / axisLength : directionWS;
                    float3 toCamera = GetCameraPositionWS() - (headWS + tailWS) * 0.5;
                    float3 side = cross(axisWS, toCamera);
                    float sideLength = length(side);
                    side = sideLength > 0.0001 ? side / sideLength : normalize(cross(axisWS, float3(0, 1, 0.01)));
                    float3 positionWS = lerp(tailWS - axisWS * halfWidth, headWS + axisWS * halfWidth, input.uv.x)
                        + side * halfWidth * (input.uv.y * 2 - 1);

                    output.positionHCS = TransformWorldToHClip(positionWS);
                    output.uv = input.uv;
                    output.detail = float4(input.shape.z, lifeT, exp(-drag * headT), 0);
                    return output;
                }

                // ビルボード層: 塊の中心を広げ、角はビュー空間で展開して常にカメラへ向ける。
                float expand;
                float3 driftOS = 0;
                if (_Layer > 3.5 && _Layer < 4.5)
                {
                    float smokeT = saturate((_Progress - 0.08) / 0.92);
                    expand = 1 - pow(1 - smokeT, 2);
                    driftOS = -_Gravity.xyz * smokeT * smokeT * 0.35;
                }
                else
                {
                    expand = 1 - pow(1 - saturate(_Progress * 3.0), 3);
                }

                float3 centerOS = input.motion.xyz * lerp(input.shape.y, input.shape.z, expand) + driftOS;
                float worldScale = length(float3(UNITY_MATRIX_M._m00, UNITY_MATRIX_M._m10, UNITY_MATRIX_M._m20));
                float halfSize = input.shape.x * lerp(1, input.shape.w, expand) * worldScale;
                float3 centerVS = TransformWorldToView(TransformObjectToWorld(centerOS));
                float2 corner = input.uv * 2 - 1;
                float3 positionVS = centerVS + float3(corner * halfSize, 0);
                output.positionHCS = TransformWViewToHClip(positionVS);
                output.uv = input.uv;
                // zw: 爆発中心から見た画面上の位置（判定半径 R を 1 とする）。塊をまたいだ中心発光に使う。
                float3 originVS = TransformWorldToView(TransformObjectToWorld(float3(0, 0, 0)));
                output.detail = float4(input.motion.w, expand, (positionVS.xy - originVS.xy) / max(worldScale, 0.0001));
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 p = input.uv * 2 - 1;
                float radius = length(p);
                float t = _Progress;
                float seed = _Seed + input.detail.x * 7.13;
                float mask = 0;
                half3 color = _BaseColor.rgb;

                if (_Layer < 0.5)
                {
                    // 発生直後の閃光と、火球の背後に残る暖色の照り返し。
                    float flash = exp(-t * 13.0);
                    float linger = 1 - smoothstep(0.06, 0.38, t);
                    mask = pow(saturate(1 - radius), 2.4) * (flash * 1.6 + linger * 0.55);
                    mask *= lerp(0.85, 1.1, Noise(p * 2.6 + seed));
                }
                else if (_Layer < 1.5)
                {
                    // 塊ごとに輪郭を崩し、中心の白熱から暗い残り火へ冷えながら侵食で消える。
                    float2 flow = float2(seed * 1.3, seed * 0.7 + t * 1.6);
                    float flameNoise = Fbm2(p * 2.4 + flow);
                    float coarseRadius = radius + (flameNoise - 0.5) * 0.42;
                    float detailNoise = EdgeDetail(p * 7.5 + float2(seed * 2.1 - t * 2.4, seed),
                        smoothstep(0.42, 0.58, coarseRadius));
                    float shapedRadius = coarseRadius + (detailNoise - 0.5) * 0.2;
                    mask = 1 - smoothstep(0.62, 0.8, shapedRadius);
                    float dissolveT = lerp(-0.25, 1.05, smoothstep(0.16, 0.8, t));
                    float erosion = saturate(flameNoise * 0.62 + detailNoise * 0.2 + (1 - shapedRadius) * 0.45);
                    mask *= smoothstep(dissolveT, dissolveT + 0.07, erosion);
                    mask *= smoothstep(0, 0.05, t);
                    // 熱は爆発全体の中心からの距離を主にし、塊ごとの縁の冷えは少しだけ足す。
                    float explosionRadius = length(input.detail.zw);
                    float heat = saturate(1.32 - explosionRadius * 1.12 + (0.4 - shapedRadius) * 0.35
                        + (flameNoise - 0.5) * 0.5 + (detailNoise - 0.5) * 0.55 - t * 1.2);
                    half3 ember = _BaseColor.rgb * half3(0.3, 0.14, 0.07);
                    // 冷えた縁は加算を弱め、明るい背景で赤紫に浮かないようにする。
                    mask *= lerp(0.55, 1, smoothstep(0, 0.35, heat));
                    color = lerp(ember, _BaseColor.rgb, smoothstep(0.05, 0.42, heat));
                    color = lerp(color, half3(3.0, 1.9, 0.75), smoothstep(0.62, 0.95, heat));
                    // 細かい谷を暗くして、もこもこした火の起伏を見せる。
                    color *= lerp(0.45, 1.15, smoothstep(0.25, 0.7, detailNoise));
                }
                else if (_Layer < 2.5)
                {
                    mask = pow(saturate(1 - radius), 2.2) * (1 - smoothstep(0.02, 0.2, t));
                    color = lerp(_BaseColor.rgb, half3(4.4, 3.6, 2.2), 1 - smoothstep(0.05, 0.4, radius));
                }
                else if (_Layer < 3.5)
                {
                    // 白熱した先端から尾へ薄れ、減速するにつれ火花色へ冷え、寿命の終わりにちらついて消える。
                    float lifeT = input.detail.y;
                    float speed = input.detail.z;
                    float across = saturate(1 - abs(input.uv.y * 2 - 1));
                    float headDot = exp(-pow((input.uv.x - 0.86) * 7.0, 2) - pow((input.uv.y - 0.5) * 5.0, 2));
                    mask = pow(across, 1.6) * smoothstep(0, 0.75, input.uv.x) + headDot * 0.7;
                    mask *= step(0, lifeT) * smoothstep(0, 0.04, lifeT) * (1 - smoothstep(0.62, 1, lifeT));
                    float sputter = Noise(float2(seed * 3.7 + t * 30.0, seed * 1.3));
                    mask *= lerp(1, smoothstep(0.3, 0.62, sputter) * 1.5, smoothstep(0.38, 0.75, lifeT));
                    color = lerp(_BaseColor.rgb, half3(4.0, 2.4, 0.9), saturate(speed * 1.4 + headDot * 0.25));
                }
                else
                {
                    // 火球の背後で膨らむ黒煙。火が消えた後も残り、ゆっくり薄れる。
                    float2 flow = float2(seed * 0.9 + t * 0.6, seed * 1.4 - t * 0.5);
                    float smokeNoise = Fbm2(p * 2.0 + flow);
                    float coarseRadius = radius + (smokeNoise - 0.5) * 0.5;
                    float detailNoise = EdgeDetail(p * 6.0 + flow * 1.7, smoothstep(0.4, 0.55, coarseRadius));
                    float shapedRadius = coarseRadius + (detailNoise - 0.5) * 0.18;
                    mask = 1 - smoothstep(0.55, 0.82, shapedRadius);
                    mask *= lerp(0.7, 1.05, smokeNoise);
                    mask *= smoothstep(0.08, 0.26, t) * (1 - smoothstep(0.7, 1, t));
                    // 上側を明るく、下側と谷を暗くしてもくもくした立体感を出す。
                    float lit = saturate(0.5 + p.y * 0.45 + (detailNoise - 0.5) * 1.4);
                    color = _BaseColor.rgb * lerp(0.4, 2.6, lit * 0.6 + detailNoise * 0.4);
                }

                return half4(color, _BaseColor.a * mask);
            }
            ENDHLSL
        }
    }
}

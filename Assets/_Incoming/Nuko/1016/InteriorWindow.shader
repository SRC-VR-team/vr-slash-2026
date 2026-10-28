// 窓ガラス用：偽の奥行き + Reflection Probe 反射（URP / Opaque）
// Mode:
//   Cube    … 外から室内を見る（Cubemap を箱に投影）
//   Photo   … 外から室内を見る（正面写真1枚 / アトラス）
//   Outdoor … 室内から外を見る（遠景 Cubemap + 任意の中景レイヤー）
Shader "Custom/InteriorWindow"
{
    Properties
    {
        [Header(Mode)]
        [KeywordEnum(Cube, Photo, Outdoor)] _Mode ("Mode", Float) = 0

        [Header(Interior Common  Cube and Photo)]
        _RoomTint   ("Room Tint (暗さ)", Color) = (0.35, 0.35, 0.35, 1)
        _RoomDepth  ("Room Depth", Range(0.1, 4)) = 1
        _Tiling     ("Rooms per Window (XY)", Vector) = (1, 1, 0, 0)

        [Header(Cube Mode)]
        _RoomCube   ("Room Cubemap", Cube) = "black" {}

        [Header(Photo Mode)]
        _RoomTex    ("Room Photo / Atlas", 2D) = "black" {}
        _AtlasSize  ("Atlas Cells (Cols, Rows)", Vector) = (1, 1, 0, 0)
        _BackWallScale ("Back Wall Size in Photo", Range(0.05, 0.95)) = 0.5
        _RandomSeed ("Random Seed", Float) = 0

        [Header(Outdoor Mode)]
        _OutdoorCube     ("Outdoor Cubemap (Panorama)", Cube) = "grey" {}
        _OutdoorExposure ("Outdoor Exposure", Range(0, 4)) = 1
        _OutdoorRotation ("Outdoor Rotation (Y deg)", Range(0, 360)) = 0
        [Toggle(_OUTDOOR_MIDLAYER)] _UseMidLayer ("Use Mid Layer", Float) = 0
        _MidTex          ("Mid Layer (RGBA)", 2D) = "black" {}
        _MidDepth        ("Mid Layer Depth", Range(0, 3)) = 0.5
        _MidTint         ("Mid Layer Tint", Color) = (1, 1, 1, 1)

        [Header(Glass)]
        _GlassColor ("Glass Color", Color) = (0.7, 0.8, 0.85, 1)
        _F0         ("Base Reflectivity", Range(0, 1)) = 0.12
        _Smoothness ("Smoothness", Range(0, 1)) = 0.95
        _ReflectionBoost ("Reflection Boost", Range(0, 3)) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _MODE_CUBE _MODE_PHOTO _MODE_OUTDOOR
            #pragma shader_feature_local _OUTDOOR_MIDLAYER

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURECUBE(_RoomCube);    SAMPLER(sampler_RoomCube);
            TEXTURE2D(_RoomTex);       SAMPLER(sampler_RoomTex);
            TEXTURECUBE(_OutdoorCube); SAMPLER(sampler_OutdoorCube);
            TEXTURE2D(_MidTex);        SAMPLER(sampler_MidTex);

            CBUFFER_START(UnityPerMaterial)
                half4  _RoomTint;
                float  _RoomDepth;
                float4 _Tiling;
                float4 _RoomTex_ST;
                float4 _AtlasSize;
                float  _BackWallScale;
                float  _RandomSeed;
                half   _OutdoorExposure;
                float  _OutdoorRotation;
                float4 _MidTex_ST;
                float  _MidDepth;
                half4  _MidTint;
                half4  _GlassColor;
                half   _F0;
                half   _Smoothness;
                half   _ReflectionBoost;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                float3 viewTS     : TEXCOORD3; // カメラ→表面（接線空間、奥が +z）
                float  fogFactor  : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO     // Quest の両目描画（Single Pass Instanced）用
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                VertexPositionInputs p = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs   n = GetVertexNormalInputs(IN.normalOS, IN.tangentOS);

                OUT.positionCS = p.positionCS;
                OUT.positionWS = p.positionWS;
                OUT.normalWS   = n.normalWS;
                OUT.uv         = IN.uv;
                OUT.fogFactor  = ComputeFogFactor(p.positionCS.z);

                float3 v = p.positionWS - GetCameraPositionWS();
                OUT.viewTS = float3(dot(v, n.tangentWS), dot(v, n.bitangentWS), -dot(v, n.normalWS));
                return OUT;
            }

            float Hash21(float2 p)
            {
                return frac(sin(dot(p, float2(12.9898, 78.233)) + _RandomSeed) * 43758.5453);
            }

            float3 RotateY(float3 d, float deg)
            {
                float r = radians(deg);
                float c = cos(r), s = sin(r);
                return float3(c * d.x - s * d.z, d.y, s * d.x + c * d.z);
            }

            // 箱へのレイキャスト：交点 (-1..1) を返す
            float3 RaycastRoom(float2 uv, float3 dir)
            {
                dir.z /= _RoomDepth;
                float3 pos = float3(uv * 2 - 1, -1);    // ガラス面 = z -1、奥の壁 = z +1
                float3 id  = 1.0 / dir;
                float3 k   = abs(id) - pos * id;
                float  t   = min(min(k.x, k.y), k.z);
                return pos + t * dir;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                // どちらの目を描いているかを戻す。これが無いと GetCameraPositionWS() が片目の位置のままになる。
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 N = normalize(IN.normalWS);
                float3 V = normalize(GetCameraPositionWS() - IN.positionWS);

                half3 behind; // ガラスの向こう側の色

            #if defined(_MODE_OUTDOOR)
                // ---- Outdoor：視線方向でパノラマを引く（遠景は視差なし）----
                float3 lookDir = RotateY(-V, _OutdoorRotation);
                behind = SAMPLE_TEXTURECUBE_LOD(_OutdoorCube, sampler_OutdoorCube, lookDir, 0).rgb * _OutdoorExposure;

                #if defined(_OUTDOOR_MIDLAYER)
                    // ---- 中景：ガラスの奥 _MidDepth の位置にある板（視差あり）----
                    float3 d = IN.viewTS;
                    float2 midUV = IN.uv + (d.xy / max(d.z, 1e-4)) * _MidDepth;
                    midUV = midUV * _MidTex_ST.xy + _MidTex_ST.zw;
                    half4 mid = SAMPLE_TEXTURE2D(_MidTex, sampler_MidTex, midUV) * _MidTint;
                    behind = lerp(behind, mid.rgb * _OutdoorExposure, mid.a);
                #endif
            #else
                float2 tiled  = IN.uv * _Tiling.xy;
                float2 roomId = floor(tiled);
                float3 hit    = RaycastRoom(frac(tiled), IN.viewTS);

                #if defined(_MODE_PHOTO)
                    // ---- Photo：正面写真に透視投影で戻す ----
                    // ガラス面(z=-1)が画像全体、奥の壁(z=+1)が _BackWallScale の大きさに写っている前提
                    float s  = _BackWallScale;
                    float zc = (1 + s) / (s - 1);
                    float2 photoUV = hit.xy * ((-1 - zc) / (hit.z - zc)) * 0.5 + 0.5;
                    photoUV = clamp(photoUV, 0.001, 0.999);

                    float2 cells = max(_AtlasSize.xy, 1);
                    float  idx   = floor(Hash21(roomId) * cells.x * cells.y);
                    float2 cell  = float2(fmod(idx, cells.x), floor(idx / cells.x));
                    float2 atlasUV = (cell + photoUV) / cells;
                    atlasUV = atlasUV * _RoomTex_ST.xy + _RoomTex_ST.zw;

                    behind = SAMPLE_TEXTURE2D_LOD(_RoomTex, sampler_RoomTex, atlasUV, 0).rgb;
                #else
                    // ---- Cube：向きが合わない場合は hit.xzy などに調整 ----
                    behind = SAMPLE_TEXTURECUBE_LOD(_RoomCube, sampler_RoomCube, hit, 0).rgb;
                #endif

                behind *= _RoomTint.rgb;
            #endif

                // ---- 反射（Reflection Probe）----
                float3 R = reflect(-V, N);
                half3 refl = GlossyEnvironmentReflection(R, 1 - _Smoothness, 1) * _ReflectionBoost;

                // ---- Fresnel 合成：正面は向こう側、斜めは映り込み ----
                half NdotV = saturate(dot(N, V));
                half F = _F0 + (1 - _F0) * pow(1 - NdotV, 5);
                half3 col = lerp(behind * _GlassColor.rgb, refl, F);

                // シーンのフォグ（Lighting の Environment）を他のマテリアルと同じように掛ける。
                col = MixFog(col, IN.fogFactor);
                return half4(col, 1);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}

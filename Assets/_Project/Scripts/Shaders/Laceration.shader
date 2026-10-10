Shader "VR2026/Effects/Laceration"
{
    Properties
    {
        _Layer ("Layer", Float) = 2
        _Age ("Age", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float2 data : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float seed : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            CBUFFER_START(UnityPerMaterial)
            float _Layer;
            float _Age;
            CBUFFER_END

            float hash(float2 p)
            {
                p = frac(p * float2(123.34,345.45));
                p += dot(p,p+34.345);
                return frac(p.x*p.y);
            }
            float noise(float2 p)
            {
                float2 cell=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(hash(cell),hash(cell+float2(1,0)),f.x),
                    lerp(hash(cell+float2(0,1)),hash(cell+1),f.x),f.y);
            }
            float fbm(float2 p)
            {
                return noise(p)*.58 + noise(p*2.07+13.2)*.28 + noise(p*4.19+7.7)*.14;
            }
            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 p=input.positionOS.xyz;
                if(_Layer > 3.5)
                {
                    float travel=1-exp(-max(0,_Age-.055-input.data.y*.04)*3.4);
                    p.xy += float2(cos(input.data.x),sin(input.data.x)*.72) * travel * (0.35+input.data.y*1.45);
                    p.y -= _Age*_Age*.25;
                }
                else if(_Layer > 1.5 && _Layer < 2.5)
                {
                    float sweep=saturate(_Age*5);
                    float angle=lerp(-.20,.10,sweep);
                    p.xy = float2(p.x*cos(angle)-p.y*sin(angle),p.x*sin(angle)+p.y*cos(angle));
                    p.xy *= .87+.16*sweep;
                }
                output.positionCS=TransformObjectToHClip(p);
                output.uv=input.uv;
                output.seed=input.data.y;
                return output;
            }
            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv=input.uv;
                float age=_Age;
                float start=smoothstep(0,.045,age);
                float3 color=0;
                float alpha=0;
                if(_Layer < .5)
                {
                    float2 p=(uv-.5)*float2(2.7,2.5)+float2(-.04,.28);
                    float glow=exp(-dot(p,p)*4.2);
                    float pulse=start*(1-smoothstep(.09,.43,age));
                    color=float3(1,.025,.045)*glow*1.6;
                    alpha=glow*pulse*.62;
                }
                else if(_Layer < 1.5)
                {
                    float2 p=(uv-.5)*2;
                    float n=fbm(p*4.1+float2(-age*.8,age*.65));
                    float n2=fbm(p*9+n*2-age);
                    float shape=1-smoothstep(.25,1,length(p*float2(.85,1.1)+float2(0,.12)));
                    float clouds=smoothstep(.32,.68,n*.7+n2*.3);
                    float envelope=smoothstep(.10,.22,age)*(1-smoothstep(.32,.96,age));
                    alpha=shape*clouds*envelope*.7;
                    color=lerp(float3(.035,.001,.012),float3(.35,.008,.025),n2)*(.9-age*.55);
                }
                else if(_Layer < 2.5)
                {
                    // Stretch the breakup along the blade; the outer cutting edge stays coherent.
                    float n=fbm(float2(uv.x*17-age*2,uv.y*3.5));
                    float fine=noise(float2(uv.x*48,uv.y*8)+n*2);
                    float ragged=.04+(1-uv.y)*(.28*n+.18*fine);
                    float inner=smoothstep(ragged,ragged+.035,uv.y);
                    float outer=1-smoothstep(.98,1,uv.y);
                    float reveal=1-smoothstep(age*9-.10,age*9+.04,uv.x);
                    float erosion=smoothstep(.12,.73,age);
                    float torn=noise(float2(uv.x*27+uv.y*3,uv.y*2.6)+n);
                    float field=uv.y*.27+n*.40+torn*.25+fine*.08;
                    float dissolve=smoothstep(erosion-.05,erosion+.035,field);
                    float tip=smoothstep(0,.025,uv.x)*(1-smoothstep(.975,1,uv.x));
                    float streak=fbm(float2(uv.x*8-age*1.7,uv.y*23+uv.x*6));
                    float rim=exp(-pow((uv.y-(.83+n*.05))/.135,2));
                    float hot=rim*(.8+.2*streak)*(1-smoothstep(.14,.39,age));
                    float body=smoothstep(.52,.83,uv.y+streak*.13);
                    color=lerp(float3(.009,.001,.008),float3(.9,.008,.025),body);
                    color=lerp(color,float3(2.8,1.25,.95),hot);
                    color+=float3(.22,.007,.006)*smoothstep(.58,.74,streak)*body;
                    alpha=inner*outer*reveal*dissolve*tip*start*(1-smoothstep(.63,.95,age));
                }
                else if(_Layer < 3.5)
                {
                    float cross=abs(uv.y-.5)*2;
                    float center=(1-smoothstep(.03,.38,cross))*pow(saturate(1-uv.x*1.6),1.1);
                    float pulse=start*(1-smoothstep(.12,.32,age));
                    color=lerp(float3(.003,.001,.004),float3(2.3,.55,.36),center);
                    alpha=pulse*(1-smoothstep(.88,1,cross));
                }
                else
                {
                    float center=1-smoothstep(.05,.65,abs(uv.y-.5)*2);
                    float fade=1-smoothstep(.27+input.seed*.12,.62+input.seed*.26,age);
                    float3 ember=lerp(float3(1.35,.055,.035),float3(1.8,.58,.39),step(.78,input.seed));
                    color=lerp(float3(.018,.001,.006),ember,center*step(.22,input.seed));
                    alpha=smoothstep(.045,.09,age)*fade;
                }
                return half4(color,saturate(alpha));
            }
            ENDHLSL
        }
    }
}

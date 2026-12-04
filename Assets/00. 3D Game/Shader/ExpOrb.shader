// 경험치구 셰이더 : 파티클 없이 셰이더 하나로 빛나는 구슬 (Exp 폴더 ExpOrb / ExpOrb_Big 프리팹)
//  - 프레넬 림 빛 : 비스듬히 보이는 가장자리만 밝힌다 pow(1 - dot(N, V), 지수)
//  - 안쪽 에너지 : 노이즈를 시간으로 흘리고(스크롤) 다른 노이즈로 밀어(왜곡) 가운데 밝기가 일렁인다
//  - 반짝임 : 잘게 흐르는 노이즈의 높은 값만 남겨 별빛처럼 깜빡인다 (원래 파티클 Shine 대신)
//  - 선 무늬 : 역장 교차 예제의 자이로이드 선 (깊이 교차선은 안 씀) // 새로 추가
//  - 맥동 : 구슬 위치로 시작 시점을 달리해 여러 개가 한꺼번에 깜빡이지 않는다
//  텍스처 없음 (노이즈는 셰이더 안에서 계산) · 조명 안 받음 · 불투명 (SRP Batcher 묶음) · 그림자 없음
//  매 프레임 CPU 계산 없음 : 움직임은 전부 _Time으로 GPU가 계산하고, 화면 밖 구슬은 그리지 않는다
//  색이 1을 넘으면(HDR) URP Bloom이 켜져 있을 때 번진다
Shader "PROJECT3D/ExpOrb"
{
    Properties
    {
        [Header(Base)]
        [HDR] _BaseColor ("기본 색", Color) = (0.0, 0.45, 1.0, 1)
        [HDR] _CoreColor ("가운데 빛 색", Color) = (0.6, 0.95, 1.0, 1)
        _CorePower       ("가운데 빛 좁히기", Range(0.5, 8)) = 2.0
        _CoreIntensity   ("가운데 빛 세기", Range(0, 4)) = 1.2

        [Header(Fresnel Rim)]
        [HDR] _RimColor  ("림 색", Color) = (0.4, 0.9, 1.0, 1)
        _RimPower        ("림 지수 (클수록 얇다)", Range(0.5, 8)) = 2.5
        _RimIntensity    ("림 세기", Range(0, 6)) = 2.0

        [Header(Energy Scroll Distort)]
        _NoiseScale      ("무늬 크기 (클수록 잘다)", Range(0.5, 12)) = 4.0
        _ScrollSpeed     ("흐름 속도", Range(0, 4)) = 0.8
        _DistortStrength ("왜곡 세기", Range(0, 2)) = 0.6
        _EnergyAmount    ("에너지 밝기 차이", Range(0, 1)) = 0.6

        [Header(Sparkle)]
        [HDR] _SparkleColor ("반짝임 색", Color) = (2.0, 2.0, 2.0, 1)
        _SparkleScale    ("반짝임 크기 (클수록 잘다)", Range(2, 40)) = 14
        _SparkleSpeed    ("반짝임 속도", Range(0, 6)) = 2.0
        _SparkleThreshold ("반짝임 문턱 (클수록 드물다)", Range(0.5, 0.99)) = 0.82

        // 새로 추가 : 역장 교차 예제의 무늬 (자이로이드 선). 깊이 교차선은 안 쓴다
        [Header(Line Pattern)]
        [HDR] _LineColor ("무늬 색", Color) = (0.6, 1.2, 2.0, 1)
        _LineScale       ("무늬 크기 (클수록 잘다)", Range(2, 40)) = 14
        _LineStrength    ("무늬 밝기", Range(0, 2)) = 0.6
        _LineWidth       ("무늬 선 굵기", Range(0.02, 0.6)) = 0.16
        _LineSpeed       ("무늬 흐름 속도", Range(0, 2)) = 0.35

        [Header(Pulse)]
        _PulseSpeed      ("맥동 속도 (초당 횟수. 3 이하)", Range(0, 3)) = 1.2
        _PulseAmount     ("맥동 세기", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "UniversalMaterialType" = "Unlit"
            "IgnoreProjector" = "True"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _CoreColor;
            half  _CorePower;
            half  _CoreIntensity;
            half4 _RimColor;
            half  _RimPower;
            half  _RimIntensity;
            float _NoiseScale;
            float _ScrollSpeed;
            float _DistortStrength;
            half  _EnergyAmount;
            half4 _SparkleColor;
            float _SparkleScale;
            float _SparkleSpeed;
            half  _SparkleThreshold;
            half4 _LineColor;    // 새로 추가
            float _LineScale;    // 새로 추가
            half  _LineStrength; // 새로 추가
            half  _LineWidth;    // 새로 추가
            float _LineSpeed;    // 새로 추가
            float _PulseSpeed;
            half  _PulseAmount;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float3 normalWS   : TEXCOORD1;
            float3 positionOS : TEXCOORD2; // 무늬는 구슬 기준 좌표로 (구슬이 움직여도 무늬가 따라간다)
            float  phase      : TEXCOORD3; // 구슬마다 다른 맥동 시작 시점 (0 ~ 1)
            float  fogFactor  : TEXCOORD4;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        // 3D → 0 ~ 1 해시
        float ExpOrbHash(float3 p)
        {
            p = frac(p * 0.1031);
            p += dot(p, p.zyx + 31.32);
            return frac((p.x + p.y) * p.z);
        }

        // 3D 값 노이즈 (0 ~ 1). 격자 8모서리 해시를 부드럽게 섞는다
        float ExpOrbNoise(float3 p)
        {
            float3 i = floor(p);
            float3 f = frac(p);
            float3 u = f * f * (3.0 - 2.0 * f);

            float n000 = ExpOrbHash(i);
            float n100 = ExpOrbHash(i + float3(1, 0, 0));
            float n010 = ExpOrbHash(i + float3(0, 1, 0));
            float n110 = ExpOrbHash(i + float3(1, 1, 0));
            float n001 = ExpOrbHash(i + float3(0, 0, 1));
            float n101 = ExpOrbHash(i + float3(1, 0, 1));
            float n011 = ExpOrbHash(i + float3(0, 1, 1));
            float n111 = ExpOrbHash(i + float3(1, 1, 1));

            float nx00 = lerp(n000, n100, u.x);
            float nx10 = lerp(n010, n110, u.x);
            float nx01 = lerp(n001, n101, u.x);
            float nx11 = lerp(n011, n111, u.x);
            return lerp(lerp(nx00, nx10, u.y), lerp(nx01, nx11, u.y), u.z);
        }

        // 새로 추가 : 자이로이드 선 무늬 (0 ~ 1). 삼각함수 세 쌍의 합이 0에 가까운 곳이 선이 된다 (이음매 없는 입체 무늬)
        float ExpOrbLines(float3 p, float width)
        {
            float g = sin(p.x) * cos(p.y) + sin(p.y) * cos(p.z) + sin(p.z) * cos(p.x);
            return 1.0 - smoothstep(0.0, width, abs(g));
        }

        Varyings ExpOrbVert(Attributes input)
        {
            Varyings output = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

            VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
            output.positionCS = positionInputs.positionCS;
            output.positionWS = positionInputs.positionWS;
            output.normalWS   = TransformObjectToWorldNormal(input.normalOS);
            output.positionOS = input.positionOS.xyz;

            float3 originWS = TransformObjectToWorld(float3(0, 0, 0)); // 구슬 위치 (구슬마다 다르다)
            output.phase = ExpOrbHash(originWS * 7.13 + 0.5);
            output.fogFactor = ComputeFogFactor(positionInputs.positionCS.z);
            return output;
        }
        ENDHLSL

        // 1. 화면에 그리기 (조명 없이 자체 발광)
        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex ExpOrbVert
            #pragma fragment ExpOrbFrag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            void ExpOrbFrag(Varyings input, out half4 outColor : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 normalWS = normalize(input.normalWS);
                float3 viewWS   = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float  facing   = saturate(dot(normalWS, viewWS)); // 정면 1, 윤곽 0
                float  time     = _Time.y;

                // 맥동 (0 ~ 1). 구슬마다 위상이 다르다
                float pulse = 0.5 + 0.5 * sin((time * _PulseSpeed + input.phase) * TWO_PI);

                // 안쪽 에너지 : 왜곡 노이즈로 좌표를 민 뒤, 위로 흐르는 노이즈 + 반대로 흐르는 잔 노이즈를 겹친다
                float3 p = input.positionOS * _NoiseScale + input.phase * 17.0;
                float  scroll = time * _ScrollSpeed;
                float  distort = ExpOrbNoise(p * 0.5 + float3(0, scroll * 0.4, 0)) - 0.5;
                float3 flowP = p + distort * _DistortStrength * 2.0;
                float  layerA = ExpOrbNoise(flowP + float3(0, -scroll, 0));
                float  layerB = ExpOrbNoise(flowP * 2.1 + float3(scroll * 0.7, 0, scroll * 0.35));
                float  energy = saturate(layerA * 0.65 + layerB * 0.35);
                float  energyMul = lerp(1.0, 0.4 + energy * 1.2, _EnergyAmount);

                // 가운데 빛 (정면일수록 밝다) / 프레넬 림 (윤곽일수록 밝다)
                float core = pow(facing, _CorePower);
                float rim  = pow(1.0 - facing, _RimPower);

                // 반짝임 : 잘게 흐르는 노이즈의 윗부분만 (가장자리에서는 줄인다)
                float sparkleNoise = ExpOrbNoise(input.positionOS * _SparkleScale + input.phase * 31.0 + float3(0, time * _SparkleSpeed, time * _SparkleSpeed * 0.5));
                float sparkle = smoothstep(_SparkleThreshold, 1.0, sparkleNoise) * facing;

                // 새로 추가 : 선 무늬 (구슬 기준 좌표, 위로 흐름. 구슬마다 위상을 달리해 무늬가 겹쳐 보이지 않게)
                float3 lineP = input.positionOS * _LineScale + float3(0, time * _LineSpeed, 0) + input.phase * 6.28;
                float  lines = ExpOrbLines(lineP, _LineWidth) * _LineStrength;

                half3 color = _BaseColor.rgb * energyMul;
                color += _CoreColor.rgb * core * energy * _CoreIntensity;
                color += _RimColor.rgb * rim * _RimIntensity * (1.0 + pulse * _PulseAmount);
                color += _LineColor.rgb * lines; // 새로 추가
                color += _SparkleColor.rgb * sparkle;
                color *= 1.0 + (pulse - 0.5) * _PulseAmount * 0.5;

                color = MixFog(color, input.fogFactor);
                outColor = half4(color, 1.0);

            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }

        // 2. 깊이만 (Depth Texture)
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex ExpOrbVert
            #pragma fragment ExpOrbDepthFrag
            #pragma multi_compile_instancing

            half ExpOrbDepthFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        // 3. 깊이 + 법선 (SSAO 등) + Rendering Layer (범위표시가 구슬 위에 안 그려지게)
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex ExpOrbVert
            #pragma fragment ExpOrbDepthNormalsFrag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            void ExpOrbDepthNormalsFrag(Varyings input, out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 normalWS = normalize(input.normalWS);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
                half3  packedNormalWS = PackFloat2To888(remappedOctNormalWS);
                outNormalWS = half4(packedNormalWS, 0.0);
            #else
                outNormalWS = half4(normalWS, 0.0);
            #endif

            #ifdef _WRITE_RENDERING_LAYERS
                outRenderingLayers = EncodeMeshRenderingLayer();
            #endif
            }
            ENDHLSL
        }
    }

    FallBack Off
}

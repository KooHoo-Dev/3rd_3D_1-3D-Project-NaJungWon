// 포격 판정 구 (Bullet_Artillery의 Sphere) : 안쪽은 완전히 투명, 테두리와 땅에 닿는 선만 빛난다
//  → 구 안쪽 바닥의 범위표시 게이지(ArtilleryRangeIndicator)가 가려지지 않고 그대로 보인다
//  1. 프레넬 림 : 비스듬히 보이는 가장자리일수록 밝다 → 돔의 윤곽
//  2. 교차선 : 씬 깊이와 내 깊이 차이가 작을수록 밝다 → 구가 땅 · 바위 · 몹에 닿는 선 (경사 / 장애물 위도 실제 모양 그대로)
//  3. 진행도(_Fill, SummonHit이 넣음) : 색이 주황 → 빨강으로 바뀌고, _WarnStart를 넘으면 밝아지며 맥동 (터지기 직전)
//  - 양면(Cull Off) : 뒤쪽 면도 그려야 땅에 닿는 선이 한 바퀴 다 보이고, 카메라가 구 안에 들어가도 보인다
//  - 더하기 혼합 · ZWrite Off · 그림자 없음
//  필요 설정 : URP Asset의 Depth Texture (PC_RPAsset 켬. Mobile_RPAsset은 꺼져 있어 교차선이 안 나온다)
//  맥동은 초당 3회 이하 (넓은 면이 빠르게 번쩍이면 광과민 위험)
Shader "PROJECT3D/ArtilleryDome"
{
    Properties
    {
        [Header(Color)]
        [HDR] _StartColor ("시작 색 (진행도 0)", Color) = (1.0, 0.57, 0.0, 1) // 바닥 범위표시 기본 색과 같은 주황
        [HDR] _EndColor   ("끝 색 (진행도 1)", Color) = (1.0, 0.0, 0.0, 1)    // 바닥 범위표시 차오르는 색과 같은 빨강

        [Header(Rim)]
        _RimPower         ("림 지수 (클수록 얇다)", Range(0.5, 8)) = 3.0
        _RimIntensity     ("림 세기", Range(0, 6)) = 2.0

        [Header(Contact Line)]
        _ContactWidth     ("교차선 폭 (m)", Range(0.01, 1)) = 0.25
        _ContactGlow      ("교차선 밝기", Range(0, 6)) = 3.0

        [Header(Warning)]
        _Fill             ("진행도 (SummonHit이 넣음)", Range(0, 1)) = 0
        _FillRimMin       ("진행도 0일 때 밝기 배율", Range(0, 1)) = 0.6
        _WarnStart        ("경고 시작 진행도", Range(0, 1)) = 0.7
        _WarnPulseSpeed   ("경고 맥동 (초당 횟수. 3 이하)", Range(0, 3)) = 2.5
        _WarnBoost        ("경고 밝기 추가", Range(0, 4)) = 1.5
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ArtilleryDome"
            Tags { "LightMode" = "UniversalForward" }

            Blend One One // 더하기 (색이 곧 밝기. 0이면 투명)
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _StartColor;
                half4 _EndColor;
                half  _RimPower;
                half  _RimIntensity;
                float _ContactWidth;
                half  _ContactGlow;
                half  _Fill;
                half  _FillRimMin;
                half  _WarnStart;
                float _WarnPulseSpeed;
                half  _WarnBoost;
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
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs positionInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positionInputs.positionCS;
                output.positionWS = positionInputs.positionWS;
                output.normalWS   = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // 1. 프레넬 림 (양면이라 법선 방향과 상관없이 abs)
                float3 normalWS = normalize(input.normalWS);
                float3 viewWS   = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float  rim      = pow(1.0 - saturate(abs(dot(normalWS, viewWS))), _RimPower);

                // 2. 교차선 : 씬 표면까지 거리(카메라 깊이 기준)가 가까울수록 1
                float2 screenUV  = GetNormalizedScreenSpaceUV(input.positionCS);
                float  sceneEye  = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float  pixelEye  = LinearEyeDepth(input.positionCS.z, _ZBufferParams);
                float  contact   = 1.0 - saturate((sceneEye - pixelEye) / max(_ContactWidth, 1e-4));
                contact *= contact;

                // 3. 진행도 : 차오를수록 밝게, 경고 구간부터 맥동
                float fillMul = lerp(_FillRimMin, 1.0, saturate(_Fill));
                float warn    = smoothstep(_WarnStart, 1.0, _Fill);
                float pulse   = 0.5 + 0.5 * sin(_Time.y * _WarnPulseSpeed * TWO_PI);
                float boost   = 1.0 + warn * _WarnBoost * (0.5 + 0.5 * pulse);

                // 색 : 진행도에 따라 주황 → 빨강 (바닥 게이지와 같은 흐름). 경고 구간은 빨강으로 맥동하다 폭발
                half3 tint  = lerp(_StartColor.rgb, _EndColor.rgb, saturate(_Fill));
                half3 color = tint * (rim * _RimIntensity + contact * _ContactGlow) * fillMul * boost;
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}

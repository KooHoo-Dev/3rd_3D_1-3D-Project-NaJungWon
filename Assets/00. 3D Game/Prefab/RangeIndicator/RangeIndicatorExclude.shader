// 범위표시 제외 표시 : 화면에는 아무것도 안 그리고, 그려진 픽셀의 스텐실에 비트 하나(8)만 켠다
//  - URP 렌더러의 Render Objects 기능(RangeIndicatorExclude)이 Player 레이어 물체를 이 머티리얼로 한 번 더 그린다 (불투명 다음)
//  - 범위표시 셰이더(Dash / Artillery)는 이 비트가 켜진 픽셀을 건너뛴다 → 플레이어 몸 위에는 절대 안 그려진다
//  왜 필요한가 : 범위표시는 Rendering Layer 텍스처로 땅인지 판정하는데, 플레이어 셰이더(lilToon)는 이 텍스처에 값을 안 써서
//               그리는 순서(시점)에 따라 플레이어 픽셀에 땅 값이 남아 땅으로 판정됐다
//  깊이 비교(LEqual)를 하므로 벽 뒤에 가려진 몸 부분은 표시되지 않는다 (그 자리의 벽에는 범위표시가 그대로 그려짐)
//  스텐실 비트 8 : URP가 쓰지 않는 사용자 비트(0 ~ 3) 중 하나. 범위표시 셰이더와 같은 값을 써야 한다
Shader "PROJECT3D/RangeIndicatorExclude"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "RangeIndicatorExclude"

            ColorMask 0
            ZWrite Off
            ZTest LEqual
            Offset -1, -1 // 몸이 이미 쓴 깊이와 같은 값 → 계산 오차로 떨어지는 픽셀이 없게 살짝 앞으로
            Cull Back

            Stencil
            {
                Ref 8
                WriteMask 8
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }

    FallBack Off
}

// ===== 새로 추가 : 돌진 범위표시 셰이더 (직사각형 몸통 + 화살촉) =====
// 상자(Cube)를 돌진 경로에 맞춰 놓으면, 상자 안에 있는 지형 표면 위에 몸통 + 화살촉을 그린다 (RangeIndicatorCommon 박스 투영)
//  상자 기준 : 오브젝트 공간 X = 폭, Z = 진행 방향(-0.5 = 시작, +0.5 = 끝), Y = 높이 (경로 높낮이를 덮게 스크립트가 맞춘다)
//  - 화살촉 : 폭 기준 크기 고정 (텍스처 비율 그대로). 화살촉 끝 = _Length (실제로 멈추는 지점)
//  - 몸통   : 나머지 길이. 줄무늬 텍스처를 화살촉 쪽에서부터 반복해 이음새가 없다
//  - 진행도 : 시작점에서 _Fill 비율만큼 _FillColor로 차오른다
Shader "PROJECT3D/DashRangeIndicator"
{
    Properties
    {
        [NoScaleOffset] _BodyTex ("몸통 텍스처 (세로 반복 줄무늬)", 2D) = "white" {}
        [NoScaleOffset] _HeadTex ("화살촉 텍스처 (위쪽이 끝)", 2D) = "white" {}
        _Color ("기본 색 (차오르기 전)", Color) = (1, 1, 1, 0.5)
        _FillColor ("차오르는 색", Color) = (1, 0, 0, 1)
        _BaseOpacity ("차오르기 전 바탕 불투명도", Range(0, 1)) = 0.08
        _FillOpacity ("차오른 곳 바탕 불투명도", Range(0, 1)) = 0.3
        _SideFade ("벽면 숨김 기준 (0 = 끔)", Range(0, 1)) = 0.35
        _Fill ("진행도", Range(0, 1)) = 0
        _Length ("길이 (스크립트가 넣음)", Float) = 5
        _Width ("폭 (스크립트가 넣음)", Float) = 1
        _LayerMask ("그릴 레이어 (스크립트가 넣음)", Integer) = 1024
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "DashRangeIndicator"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front

            // 새로 추가 : 스텐실 비트 8이 켜진 픽셀(Player 레이어 몸)은 건너뛴다 (RangeIndicatorExclude.shader 참고)
            Stencil
            {
                Ref 0
                ReadMask 8
                Comp Equal
            }

            HLSLPROGRAM
            #pragma vertex RangeVert
            #pragma fragment Frag
            #pragma target 4.5

            #include "RangeIndicatorCommon.hlsl"

            TEXTURE2D(_BodyTex); SAMPLER(sampler_BodyTex);
            TEXTURE2D(_HeadTex); SAMPLER(sampler_HeadTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _FillColor;
                float _BaseOpacity;
                float _FillOpacity;
                float _SideFade;
                float _Fill;
                float _Length;
                float _Width;
                int   _LayerMask;
            CBUFFER_END

            static const float HEAD_ASPECT = 512.0 / 154.0; // 화살촉 텍스처 세로 / 가로 (길이 = 폭 × 이 값)
            static const float BODY_ASPECT = 256.0 / 154.0; // 몸통 텍스처 한 장의 세로 / 가로
            static const float HEAD_TIP    = 0.273;         // 화살촉 텍스처에서 삼각형이 차지하는 위쪽 비율

            half4 Frag(RangeVaryings input) : SV_Target
            {
                RangeSurface surface = GetRangeSurface(input);
                float upFacing = GetRangeUpFacing(surface); // 화면 미분이라 분기 전에 계산

                // 상자 안의 표면만 + 그릴 레이어만
                float3 p = TransformWorldToObject(surface.positionWS);
                if (any(abs(p) > 0.5)) return 0;
                if (!IsRangeLayer(surface, _LayerMask)) return 0;

                float width = max(_Width, 1e-3);
                float u = p.x + 0.5;                 // 폭 방향 0 ~ 1
                float along = (p.z + 0.5) * _Length; // 시작점에서 진행 방향 거리 (m)

                float headLength = width * HEAD_ASPECT;
                float headStart = _Length - headLength; // 짧으면 음수 → 화살촉 아래쪽이 잘려서 보인다

                float texAlpha;
                float shape; // 바탕을 칠할 모양 (화살촉 삼각형 밖은 0)
                if (along >= headStart)
                {
                    float v = (along - headStart) / headLength; // 0 = 화살촉 아래, 1 = 끝
                    texAlpha = SAMPLE_TEXTURE2D_LOD(_HeadTex, sampler_HeadTex, float2(u, v), 0).a;
                    float tip = (1.0 - v) / HEAD_TIP; // 삼각형 구간에서 남은 반폭 비율
                    shape = (v < 1.0 - HEAD_TIP) ? 1.0 : step(abs(u - 0.5) * 2.0, tip);
                }
                else
                {
                    float v = frac((along - headStart) / (width * BODY_ASPECT)); // 화살촉 쪽부터 반복 → 이음새 없음
                    texAlpha = SAMPLE_TEXTURE2D_LOD(_BodyTex, sampler_BodyTex, float2(u, v), 0).a;
                    shape = 1.0;
                }

                float filled = (_Fill > 0.0 && along <= _Fill * _Length) ? 1.0 : 0.0;
                half4 color = lerp(_Color, _FillColor, filled);
                float opacity = lerp(_BaseOpacity, _FillOpacity, filled);
                float alpha = saturate(texAlpha + opacity * shape) * color.a;

                if (_SideFade > 0.0)
                    alpha *= smoothstep(_SideFade - 0.15, _SideFade + 0.05, upFacing);

                return half4(color.rgb, alpha);
            }
            ENDHLSL
        }
    }
}

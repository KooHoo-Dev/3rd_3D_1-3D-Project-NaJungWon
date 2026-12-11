// ===== 새로 추가 : 포격 범위표시 셰이더 (구 판정) =====
// 판정 구를 감싸는 상자(Cube)를 그리면서, 픽셀마다 실제 표면을 복원해 판정 구와 겹치는 곳을 칠한다 (RangeIndicatorCommon 박스 투영)
//  1. 표면이 구 안 + 그릴 레이어 → 그 표면에 그린다
//     경사 / 장애물 위에서도 "구와 표면이 실제로 겹치는 모양" 그대로 (구 중심보다 높거나 낮으면 그만큼 작아진다)
//  2. 그 밖 (표면이 구 아래 / 구 밖) → 구 중심 높이의 수평 원에 그린다 (낭떠러지 위 등 허공)
//  [변경] 1은 항상 그리고, 2는 _AirMode = 1 일 때만 그린다 (스크립트가 범위 안 바닥을 재서 넣는다)
//     내리막처럼 바닥이 구를 조금 벗어난 정도면 허공 원 없이 구 안 바닥만 → 두 겹으로 그려지던 것
//  - 원 텍스처는 구 중심에서의 거리(반경 비율)로 펼쳐서, 텍스처 테두리 = 실제 판정 경계
//  - 진행도 : 중심에서 바깥으로 _Fill 비율만큼 _FillColor로 차오른다
Shader "PROJECT3D/ArtilleryRangeIndicator"
{
    Properties
    {
        [NoScaleOffset] _CircleTex ("원 텍스처", 2D) = "white" {}
        _Color ("기본 색 (차오르기 전)", Color) = (1, 0.57, 0, 1) // [변경] 빨강 → 주황 (주황에서 빨강으로 차오른다)
        _FillColor ("차오르는 색", Color) = (1, 0, 0, 1)          // [변경] 주황 → 빨강
        _BaseOpacity ("차오르기 전 바탕 불투명도", Range(0, 1)) = 0.1
        _FillOpacity ("차오른 곳 바탕 불투명도", Range(0, 1)) = 0.35
        _SideFade ("벽면 숨김 기준 (0 = 끔)", Range(0, 1)) = 0
        _Fill ("진행도", Range(0, 1)) = 0
        _Center ("구 중심 (스크립트가 넣음)", Vector) = (0, 0, 0, 0)
        _Radius ("구 반경 (스크립트가 넣음)", Float) = 1
        _LayerMask ("그릴 레이어 (스크립트가 넣음)", Integer) = 3072
        _AirMode ("허공에 그리기 (스크립트가 넣음)", Float) = 0 // 새로 추가
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "ArtilleryRangeIndicator"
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

            TEXTURE2D(_CircleTex); SAMPLER(sampler_CircleTex);

            CBUFFER_START(UnityPerMaterial)
                half4  _Color;
                half4  _FillColor;
                float  _BaseOpacity;
                float  _FillOpacity;
                float  _SideFade;
                float  _Fill;
                float4 _Center;
                float  _Radius;
                int    _LayerMask;
                float  _AirMode; // 새로 추가
            CBUFFER_END

            static const float TEX_EDGE = 0.977; // 원 텍스처에서 바깥 테두리가 끝나는 반경 (텍스처 반폭 비율)
            static const float EDGE = 0.01;      // 경계 부드럽게

            // d = 구 중심에서의 거리 / 반경, direction = 중심에서 바깥 방향(수평)
            half4 Shade(float d, float2 direction)
            {
                float inside = 1.0 - smoothstep(1.0 - EDGE, 1.0, d);
                if (inside <= 0.0) return 0;

                float len = length(direction);
                float2 dir = (len > 1e-5) ? direction / len : float2(0, 0);
                float2 uv = 0.5 + dir * (0.5 * TEX_EDGE * d);
                float texAlpha = SAMPLE_TEXTURE2D_LOD(_CircleTex, sampler_CircleTex, uv, 0).a;

                float filled = (_Fill > 0.0 && d <= _Fill) ? 1.0 : 0.0;
                half4 color = lerp(_Color, _FillColor, filled);
                float opacity = lerp(_BaseOpacity, _FillOpacity, filled);
                return half4(color.rgb, saturate(texAlpha + opacity) * color.a * inside);
            }

            half4 Frag(RangeVaryings input) : SV_Target
            {
                RangeSurface surface = GetRangeSurface(input);
                float upFacing = GetRangeUpFacing(surface); // 화면 미분이라 분기 전에 계산
                float3 center = _Center.xyz;
                float radius = max(_Radius, 1e-4);

                // 1. 표면이 구 안 → 표면에 그린다
                float3 offset = surface.positionWS - center;
                float surfaceD = length(offset) / radius;
                if (surfaceD <= 1.0 && IsRangeLayer(surface, _LayerMask))
                {
                    half4 color = Shade(surfaceD, offset.xz);
                    if (_SideFade > 0.0)
                        color.a *= smoothstep(_SideFade - 0.15, _SideFade + 0.05, upFacing);
                    return color;
                }

                // 2. 그 밖 → 구 중심 높이의 수평 원 (표면보다 카메라 쪽에 있을 때만 = 다른 물체에 가려지지 않을 때)
                if (_AirMode < 0.5) return 0; // [변경] 범위 대부분이 구 안 바닥이면 허공에 그리지 않는다
                if (abs(surface.rayDir.y) < 1e-4) return 0;
                float planeDistance = (center.y - surface.cameraWS.y) / surface.rayDir.y;
                if (planeDistance <= 0.0 || planeDistance >= surface.distance) return 0;

                float2 planeOffset = (surface.cameraWS + surface.rayDir * planeDistance).xz - center.xz;
                return Shade(length(planeOffset) / radius, planeOffset);
            }
            ENDHLSL
        }
    }
}

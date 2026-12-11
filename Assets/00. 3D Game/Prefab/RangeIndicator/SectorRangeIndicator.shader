// ===== 새로 추가 : 부채꼴 범위표시 셰이더 (브레스) =====
// 상자(Cube)를 부채꼴을 덮게 놓으면, 상자 안에 있는 지형 표면 위에 부채꼴을 그린다 (RangeIndicatorCommon 박스 투영)
//  DTT Arc 영역과 같은 구성 : 가운데 = 원 텍스처를 부채꼴만큼 잘라서, 양쪽 변 = Arc 텍스처(왼쪽) / Arc Mirrored 텍스처(오른쪽)
//  - 기준 : _Origin(부채꼴 꼭짓점), _Forward(가운데 방향, 수평), _Radius(반경), _HalfAngle(반각, 도)
//  - 원 텍스처는 꼭짓점에서의 거리(반경 비율)로 펼쳐서, 텍스처 테두리 = 실제 판정 경계 (포격 범위표시와 같은 방식)
//  - 변 텍스처 : 텍스처 가로 0.5 = 변 선, 세로 0 → 1 = 꼭짓점 → 바깥 끝. 텍스처 한 장 크기 = 반경 × 반경
//  - 진행도 : 꼭짓점에서 바깥으로 _Fill 비율만큼 _FillColor로 차오른다
//  - [변경] 꼭짓점에서 거리마다 높이 범위가 다르다 (브레스 줄기 원뿔 : 입 쪽 _BandStart → 끝 _BandEnd)
//           바닥 높이가 그 거리의 높이 범위 안인 땅 · 장애물에만 그린다 (높거나 낮은 곳은 비움)
Shader "PROJECT3D/SectorRangeIndicator"
{
    Properties
    {
        [NoScaleOffset] _CircleTex ("원 텍스처 (가운데)", 2D) = "white" {}
        [NoScaleOffset] _EdgeTex ("왼쪽 변 텍스처 (Arc)", 2D) = "black" {}
        [NoScaleOffset] _EdgeMirrorTex ("오른쪽 변 텍스처 (Arc Mirrored)", 2D) = "black" {}
        _Color ("기본 색 (차오르기 전)", Color) = (1, 0.57, 0, 1)
        _FillColor ("차오르는 색", Color) = (1, 0, 0, 1)
        _BaseOpacity ("차오르기 전 바탕 불투명도", Range(0, 1)) = 0.1
        _FillOpacity ("차오른 곳 바탕 불투명도", Range(0, 1)) = 0.35
        _SideFade ("벽면 숨김 기준 (0 = 끔)", Range(0, 1)) = 0.35
        _Fill ("진행도", Range(0, 1)) = 0
        _Origin ("꼭짓점 (스크립트가 넣음)", Vector) = (0, 0, 0, 0)
        _Forward ("가운데 방향 (스크립트가 넣음)", Vector) = (0, 0, 1, 0)
        _Radius ("반경 (스크립트가 넣음)", Float) = 1
        _HalfAngle ("반각 (스크립트가 넣음, 도)", Float) = 45
        _LayerMask ("그릴 레이어 (스크립트가 넣음)", Integer) = 1024
        _BandStart ("입 쪽 높이 범위 (스크립트가 넣음. x 입 거리 · y 중심 · z 절반)", Vector) = (0, 0, 4, 0) // 새로 추가
        _BandEnd ("끝 높이 범위 (스크립트가 넣음. y 중심 · z 절반)", Vector) = (0, 0, 4, 0)                // 새로 추가
        _BandTilt ("바닥 기울기 (스크립트가 넣음. xy = x · z 1m당 높이)", Vector) = (0, 0, 0, 0)             // 새로 추가
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "SectorRangeIndicator"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front

            // 스텐실 비트 8이 켜진 픽셀(Player 레이어 몸)은 건너뛴다 (RangeIndicatorExclude.shader 참고)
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

            TEXTURE2D(_CircleTex);     SAMPLER(sampler_CircleTex);
            TEXTURE2D(_EdgeTex);       SAMPLER(sampler_EdgeTex);
            TEXTURE2D(_EdgeMirrorTex); SAMPLER(sampler_EdgeMirrorTex);

            CBUFFER_START(UnityPerMaterial)
                half4  _Color;
                half4  _FillColor;
                float  _BaseOpacity;
                float  _FillOpacity;
                float  _SideFade;
                float  _Fill;
                float4 _Origin;
                float4 _Forward;
                float  _Radius;
                float  _HalfAngle;
                int    _LayerMask;
                float4 _BandStart; // 새로 추가
                float4 _BandEnd;   // 새로 추가
                float4 _BandTilt;  // 새로 추가
            CBUFFER_END

            static const float TEX_EDGE = 0.977; // 원 텍스처에서 바깥 테두리가 끝나는 반경 (텍스처 반폭 비율) - 포격과 같음
            static const float EDGE = 0.01;      // 경계 부드럽게

            half4 Frag(RangeVaryings input) : SV_Target
            {
                RangeSurface surface = GetRangeSurface(input);
                float upFacing = GetRangeUpFacing(surface); // 화면 미분이라 분기 전에 계산

                // [변경] 높이 범위 안 땅 · 장애물에만 그린다 (허공 평면 삭제 : 경사 경계에서 바닥 그림과 허공 평면이 이어 붙어 일그러지던 것)
                //  범위보다 높거나 낮은 곳은 브레스 줄기가 닿지 않는 곳 → 비워 둔다 (= 안전한 곳)
                float3 drawPosition = surface.positionWS;
                if (IsRangeLayer(surface, _LayerMask) == false) return 0;

                float radius = max(_Radius, 1e-4);
                float2 offset = drawPosition.xz - _Origin.xz; // [변경] 표면 → 그릴 자리
                float distance = length(offset);

                // 새로 추가 : 이 거리의 높이 범위 (입 쪽 → 끝으로 중심 · 절반이 이어진다. SectorRangeIndicator.GetBandAt과 같은 계산)
                float bandT = saturate((distance - _BandStart.x) / max(radius - _BandStart.x, 0.01));
                float bandCenter = lerp(_BandStart.y, _BandEnd.y, bandT) + dot(_BandTilt.xy, offset) * bandT; // [변경] + 보스가 선 경사 기울기
                float bandHalf = lerp(_BandStart.z, _BandEnd.z, bandT);
                float groundY = _BandEnd.y + dot(_BandTilt.xy, offset); // [변경] 보스가 선 바닥 평면 ± 끝 절반도 범위 (옆 경사 · 보스 앞 바닥이 비던 것)
                if (abs(drawPosition.y - bandCenter) > bandHalf && abs(drawPosition.y - groundY) > _BandEnd.z) return 0;
                float d = distance / radius; // 꼭짓점에서 거리 비율 (0 ~ 1)
                if (d > 1.0) return 0;

                // 가운데 방향과의 각도 (오른쪽 +). 반각 밖이면 안 그림
                float2 forward = normalize(_Forward.xz);
                float2 right = float2(forward.y, -forward.x);
                float angle = degrees(atan2(dot(offset, right), dot(offset, forward)));
                float halfAngle = _HalfAngle;
                if (abs(angle) > halfAngle) return 0;
                float inside = 1.0 - smoothstep(1.0 - EDGE, 1.0, d);

                // 1. 가운데 : 원 텍스처를 꼭짓점 기준 거리로 펼친다 (바깥 테두리 = 부채꼴 호)
                float2 dir = (distance > 1e-5) ? offset / distance : float2(0, 0);
                float circleAlpha = SAMPLE_TEXTURE2D_LOD(_CircleTex, sampler_CircleTex, 0.5 + dir * (0.5 * TEX_EDGE * d), 0).a;

                // 2. 양쪽 변 : 변 선에서 안쪽으로 떨어진 거리(수직) / 변을 따라 간 거리 → 텍스처 좌표 (한 장 = 반경 × 반경)
                float leftRad  = radians(angle + halfAngle);  // 왼쪽 변에서 안쪽으로 돈 각도
                float rightRad = radians(halfAngle - angle);  // 오른쪽 변에서 안쪽으로 돈 각도
                float2 leftUV  = float2(0.5 + distance * sin(leftRad) / radius, distance * cos(leftRad) / radius);
                float2 rightUV = float2(0.5 - distance * sin(rightRad) / radius, distance * cos(rightRad) / radius);
                float leftAlpha  = SAMPLE_TEXTURE2D_LOD(_EdgeTex, sampler_EdgeTex, saturate(leftUV), 0).a;
                float rightAlpha = SAMPLE_TEXTURE2D_LOD(_EdgeMirrorTex, sampler_EdgeMirrorTex, saturate(rightUV), 0).a;
                float texAlpha = max(circleAlpha, max(leftAlpha, rightAlpha));

                float filled = (_Fill > 0.0 && d <= _Fill) ? 1.0 : 0.0;
                half4 color = lerp(_Color, _FillColor, filled);
                float opacity = lerp(_BaseOpacity, _FillOpacity, filled);
                float alpha = saturate(texAlpha + opacity) * color.a * inside;

                if (_SideFade > 0.0)
                    alpha *= smoothstep(_SideFade - 0.15, _SideFade + 0.05, upFacing);

                return half4(color.rgb, alpha);
            }
            ENDHLSL
        }
    }
}

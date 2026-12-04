// ===== 새로 추가 : 범위표시 셰이더 공통 (돌진 / 포격) =====
// 지면 범위 표시(박스 투영) 방식 : 상자(Cube)를 그리면서, 화면 픽셀마다 깊이 텍스처로 "그 픽셀에 보이는 실제 표면" 위치를 복원한다
//  - 카메라 → 상자 면 위의 점으로 이어지는 시선을, 깊이 텍스처의 거리만큼 늘리면 그 끝이 실제 표면이다
//  - 상자의 안쪽 면(Cull Front) + ZTest Always : 카메라가 상자 안에 들어가도 보이고, 한 픽셀에 한 번만 그린다
//    가림은 위의 복원으로 직접 판정한다 (표면이 상자 밖이면 안 그림)
//  - 몹 / 플레이어 제외 : Rendering Layer 텍스처를 읽어 _LayerMask 레이어 물체에만 그린다
//    (렌더러 Rendering Layer = GameObject 레이어 번호. PROJECT3D.DecalGroundLayer 규칙)
//  - [변경] 플레이어는 Rendering Layer를 안 쓰는 셰이더(lilToon)라 위 판정이 그리는 순서에 따라 틀린다
//    → Player 레이어는 스텐실 비트 8로 따로 뺀다 (RangeIndicatorExclude.shader + 렌더러 Render Objects, 각 셰이더의 Stencil 블록)
// 필요 설정 : URP Asset Depth Texture 켬 / Renderer의 Decal 기능 + Decal Layers 켬 (Rendering Layer 텍스처를 만들어 준다)
// 원근 카메라 기준
#ifndef PROJECT3D_RANGE_INDICATOR_COMMON_INCLUDED
#define PROJECT3D_RANGE_INDICATOR_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareRenderingLayerTexture.hlsl"

struct RangeAttributes
{
    float4 positionOS : POSITION;
};

struct RangeVaryings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
};

RangeVaryings RangeVert(RangeAttributes input)
{
    RangeVaryings output;
    output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
    output.positionCS = TransformWorldToHClip(output.positionWS);
    return output;
}

// 이 픽셀에 보이는 실제 표면 정보
struct RangeSurface
{
    float3 cameraWS;   // 카메라 위치
    float3 rayDir;     // 카메라 → 픽셀 시선 방향 (정규화)
    float  distance;   // 카메라 → 표면 거리 (시선 방향)
    float3 positionWS; // 표면 월드 위치
    uint   layer;      // 표면 렌더러의 Rendering Layer
    float2 uv;         // 새로 추가 : 화면 UV (0 ~ 1)
    int2   pixel;      // 새로 추가 : 화면 픽셀 좌표 (이웃 픽셀 검사용)
};

RangeSurface GetRangeSurface(RangeVaryings input)
{
    RangeSurface surface;
    float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);

    surface.cameraWS = _WorldSpaceCameraPos;
    float3 toPixel = input.positionWS - surface.cameraWS;
    float pixelEye = max(-TransformWorldToView(input.positionWS).z, 1e-4); // 상자 면의 눈 깊이
    float sceneEye = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams); // 실제 표면의 눈 깊이

    surface.rayDir = normalize(toPixel);
    surface.distance = length(toPixel) * (sceneEye / pixelEye); // 같은 시선 위에서 깊이 비율만큼 늘린다
    surface.positionWS = surface.cameraWS + surface.rayDir * surface.distance;
    surface.layer = LoadSceneRenderingLayer(uint2(input.positionCS.xy));
    surface.uv = uv;                         // 새로 추가
    surface.pixel = int2(input.positionCS.xy); // 새로 추가
    return surface;
}

// 새로 추가 : 화면 픽셀(이웃 픽셀 포함)의 실제 표면 월드 위치 (깊이 텍스처)
float3 GetRangePixelPosition(int2 pixel)
{
    int2 size = int2(_ScaledScreenParams.xy);
    pixel = clamp(pixel, int2(0, 0), size - 1);
    float2 uv = (pixel + 0.5) / _ScaledScreenParams.xy;

    float depth = SampleSceneDepth(uv);
#if !UNITY_REVERSED_Z
    depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
#endif
    return ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
}

// 새로 추가 : 한 축(가로 / 세로)의 기울기. 양쪽 이웃 중 "같은 레이어 + 더 가까운" 쪽을 고른다
//  장애물이 디더로 반투명하면 이웃 픽셀이 땅 / 장애물로 번갈아 나와서, 한쪽만 보면(ddx / ddy) 기울기가 튄다
float3 GetRangeAxisSlope(float3 center, uint centerLayer, int2 pixel, int2 offset)
{
    float3 plus  = GetRangePixelPosition(pixel + offset);
    float3 minus = GetRangePixelPosition(pixel - offset);
    bool plusSame  = LoadSceneRenderingLayer(uint2(clamp(pixel + offset, int2(0, 0), int2(_ScaledScreenParams.xy) - 1))) == centerLayer;
    bool minusSame = LoadSceneRenderingLayer(uint2(clamp(pixel - offset, int2(0, 0), int2(_ScaledScreenParams.xy) - 1))) == centerLayer;

    float3 plusSlope  = plus - center;
    float3 minusSlope = center - minus;

    if (plusSame != minusSame) return plusSame ? plusSlope : minusSlope; // 같은 레이어 쪽
    return (dot(plusSlope, plusSlope) <= dot(minusSlope, minusSlope)) ? plusSlope : minusSlope; // 더 가까운 쪽
}

// 표면이 그릴 레이어인가
bool IsRangeLayer(RangeSurface surface, int layerMask)
{
    return (surface.layer & (uint)layerMask) != 0u;
}

// 표면의 위쪽을 향하는 정도 (벽면 번짐 줄이기용. 1 = 바닥, 0 = 벽)
//  [변경] 화면 미분(ddx / ddy) → 이웃 픽셀 깊이를 직접 읽어 같은 표면 쪽으로 기울기를 잰다
//         장애물이 디더 반투명일 때 땅이 벽으로 판정돼 돌진 범위표시(_SideFade)가 지워지던 문제
//  가장자리에서 튀지 않게 카메라 쪽으로 뒤집기
float GetRangeUpFacing(RangeSurface surface)
{
    float3 center = GetRangePixelPosition(surface.pixel);
    float3 slopeX = GetRangeAxisSlope(center, surface.layer, surface.pixel, int2(1, 0));
    float3 slopeY = GetRangeAxisSlope(center, surface.layer, surface.pixel, int2(0, 1));
    float3 normal = cross(slopeY, slopeX);
    if (dot(normal, normal) < 1e-12) return 1.0; // 기울기를 못 재면 바닥으로 본다
    normal = normalize(normal);
    if (dot(normal, -surface.rayDir) < 0.0) normal = -normal;
    return normal.y;
}

#endif

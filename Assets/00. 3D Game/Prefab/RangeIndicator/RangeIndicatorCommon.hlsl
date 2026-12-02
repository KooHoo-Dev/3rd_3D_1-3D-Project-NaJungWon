// ===== 새로 추가 : 범위표시 셰이더 공통 (돌진 / 포격) =====
// 지면 범위 표시(박스 투영) 방식 : 상자(Cube)를 그리면서, 화면 픽셀마다 깊이 텍스처로 "그 픽셀에 보이는 실제 표면" 위치를 복원한다
//  - 카메라 → 상자 면 위의 점으로 이어지는 시선을, 깊이 텍스처의 거리만큼 늘리면 그 끝이 실제 표면이다
//  - 상자의 안쪽 면(Cull Front) + ZTest Always : 카메라가 상자 안에 들어가도 보이고, 한 픽셀에 한 번만 그린다
//    가림은 위의 복원으로 직접 판정한다 (표면이 상자 밖이면 안 그림)
//  - 몹 / 플레이어 제외 : Rendering Layer 텍스처를 읽어 _LayerMask 레이어 물체에만 그린다
//    (렌더러 Rendering Layer = GameObject 레이어 번호. PROJECT3D.DecalGroundLayer 규칙)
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
    return surface;
}

// 표면이 그릴 레이어인가
bool IsRangeLayer(RangeSurface surface, int layerMask)
{
    return (surface.layer & (uint)layerMask) != 0u;
}

// 표면의 위쪽을 향하는 정도 (벽면 번짐 줄이기용. 1 = 바닥, 0 = 벽)
//  복원한 위치를 화면 미분해서 법선을 만든다 (가장자리에서 튀지 않게 카메라 쪽으로 뒤집기)
float GetRangeUpFacing(RangeSurface surface)
{
    float3 normal = normalize(cross(ddy(surface.positionWS), ddx(surface.positionWS)));
    if (dot(normal, -surface.rayDir) < 0.0) normal = -normal;
    return normal.y;
}

#endif

// 카메라 가림 디더 투명 : 4x4 Bayer 무늬로 픽셀을 버려서 반투명처럼 보이게 한다 (반투명 정렬 없이 불투명 그대로)
//  - _OccluderFade : 0 = 다 보임, 1 = 다 사라짐
//  - CBUFFER(UnityPerMaterial) 밖의 전역 값 → 머티리얼 속성이 아니라서 SRP Batcher가 그대로 유지된다
//    기본값 0(보임). 가린 오브젝트만 렌더러마다 MaterialPropertyBlock으로 넣는다 (FadeTarget)
#ifndef PROJECT3D_ENV_DITHER_INCLUDED
#define PROJECT3D_ENV_DITHER_INCLUDED

float _OccluderFade;

// positionCS : 프래그먼트의 SV_POSITION (xy = 화면 픽셀 좌표)
void EnvDitherClip(float4 positionCS)
{
    // 4x4 Bayer 행렬 (0~15) : 이웃 픽셀끼리 값이 고르게 흩어져 있어 무늬가 덜 보인다
    static const float bayer[16] =
    {
         0,  8,  2, 10,
        12,  4, 14,  6,
         3, 11,  1,  9,
        15,  7, 13,  5
    };

    uint2 pixel = (uint2)positionCS.xy % 4;
    float threshold = (bayer[pixel.y * 4 + pixel.x] + 0.5) / 16.0; // 0.03 ~ 0.97

    // fade가 문턱값보다 크면 그 픽셀을 버린다 (fade 0 = 하나도 안 버림, 1 = 전부 버림)
    clip(threshold - _OccluderFade);
}

#endif

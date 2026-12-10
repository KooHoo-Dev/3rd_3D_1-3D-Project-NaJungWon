// 새로 추가 : 보스 용암 장판 (바닥에 눕힌 원 한 장)
//  - 가운데 : 흐르는 노이즈 두 층을 곱해 검은 껍질 사이로 빛나는 용암 (노이즈 불꽃과 같은 원리, 위로 대신 옆으로 천천히 흐른다)
//  - 바깥   : 폭발 뒤에 남은 그을린 원 (검게 탄 고리 + 용암 쪽 가장자리만 붉게 달아오름 + 불씨 점)
//  - [변경] 파티클(눕힌 빌보드) → 범위표시와 같은 박스 투영 (RangeIndicatorCommon) : 장판을 감싸는 상자(Cube)를 그리며
//           깊이 텍스처로 실제 바닥을 복원해 울퉁불퉁한 바닥 위에 그대로 붙는다 (허공에 뜨지 않음)
//  - [변경] 나타났다 사라지는 건 정점 색 대신 _Alpha (BossLavaSurface가 MaterialPropertyBlock으로 넣는다)
Shader "PROJECT3D/BossLavaPool"
{
    Properties
    {
        // 노이즈는 데이터라 sRGB 끔, Wrap Repeat (에디터 메뉴가 그렇게 만든다)
        [NoScaleOffset] _NoiseTex ("노이즈 텍스처", 2D) = "linearGrey" {}
        _NoiseScale  ("노이즈 크기", Range(0.5, 4)) = 1.6
        _FlowSpeed   ("흐름 속도", Range(0, 2)) = 0.4

        [Header(Lava)]
        _CrustColor  ("껍질 색", Color) = (0.12, 0.03, 0.02, 1)
        _HotColor    ("용암 색", Color) = (1, 0.32, 0.04, 1)
        _CoreColor   ("가장 뜨거운 색", Color) = (1, 0.85, 0.35, 1)
        _Intensity   ("용암 세기 (HDR)", Range(0, 6)) = 2.5
        _LavaRadius  ("용암 반경 (원 반지름 1 기준)", Range(0.1, 0.95)) = 0.62
        _CrackLow    ("균열 시작", Range(0, 1)) = 0.35
        _CrackHigh   ("균열 끝", Range(0, 1)) = 0.75
        _Pulse       ("맥동 세기", Range(0, 0.5)) = 0.15

        [Header(Scorch Ring)]
        _ScorchColor ("그을린 색", Color) = (0.05, 0.035, 0.03, 1)
        _GlowColor   ("달아오른 가장자리 색", Color) = (1, 0.25, 0.03, 1)
        _RingRadius  ("그을린 원 반경", Range(0.2, 1)) = 0.95
        _RingAlpha   ("그을린 원 진하기", Range(0, 1)) = 0.85
        _GlowWidth   ("가장자리 빛 폭", Range(0.01, 0.3)) = 0.08
        _EdgeJitter  ("가장자리 울퉁불퉁", Range(0, 0.4)) = 0.15

        [Header(Projection)]
        _Alpha       ("진하기 (BossLavaSurface가 넣음)", Range(0, 1)) = 1
        _LayerMask   ("그릴 레이어 (기본 Ground)", Integer) = 1024
        _SideFade    ("벽면 숨김 기준 (0 = 끔)", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-20" "RenderPipeline" = "UniversalPipeline" } // [변경] 범위표시보다 먼저

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            // 알파 혼합 : 그을린 원은 바닥을 어둡게 덮어야 해서 더하기가 아니라 알파
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always // [변경] 박스 투영 : 상자 안쪽 면만, 가림은 복원한 표면으로 직접 판정
            Cull Front

            // [변경] Player 몸 위에는 안 그린다 (범위표시와 같은 스텐실 규칙)
            Stencil
            {
                Ref 0
                ReadMask 8
                Comp Equal
            }

            HLSLPROGRAM
            #pragma vertex RangeVert
            #pragma fragment frag
            #pragma target 4.5

            #include "Assets/00. 3D Game/Prefab/RangeIndicator/RangeIndicatorCommon.hlsl" // [변경] Core.hlsl → 박스 투영 공통

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float _NoiseScale;
                float _FlowSpeed;
                float4 _CrustColor;
                float4 _HotColor;
                float4 _CoreColor;
                float _Intensity;
                float _LavaRadius;
                float _CrackLow;
                float _CrackHigh;
                float _Pulse;
                float4 _ScorchColor;
                float4 _GlowColor;
                float _RingRadius;
                float _RingAlpha;
                float _GlowWidth;
                float _EdgeJitter;
                float _Alpha;
                int _LayerMask;
                float _SideFade;
            CBUFFER_END

            float Noise(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_NoiseTex, sampler_NoiseTex, uv, 0).r; // [변경] 분기 안에서 읽으므로 밉맵 0 고정
            }

            float4 frag(RangeVaryings input) : SV_Target
            {
                // [변경] 이 픽셀에 보이는 실제 바닥 → 상자 기준 좌표 (상자 = 한 변 1인 Cube) → 예전 빌보드 uv와 같은 0 ~ 1
                RangeSurface surface = GetRangeSurface(input);
                float upFacing = GetRangeUpFacing(surface);
                float3 local = TransformWorldToObject(surface.positionWS);
                if (any(abs(local) > 0.5) || !IsRangeLayer(surface, _LayerMask)) return 0;

                float side = _SideFade > 0.0 ? smoothstep(_SideFade - 0.15, _SideFade + 0.05, upFacing) : 1.0;
                float heightFade = smoothstep(0.5, 0.4, abs(local.y));
                float2 uv = local.xz + 0.5;

                float t = _Time.y * _FlowSpeed;

                // 원 중심 기준 좌표 (가장자리 = 반지름 1)
                float2 p = uv * 2 - 1;
                float r = length(p);

                // 가장자리를 노이즈로 흔들어 매끈한 원이 아니게
                float jitter = (Noise(uv * 1.3 + 0.71) - 0.5) * _EdgeJitter;
                float rj = r + jitter;

                // 용암 : 두 층의 화면 속도 · 방향을 다르게 흘려 곱한다 (계속 모양이 바뀌며 끓는다)
                float n1 = Noise(uv * _NoiseScale + float2(t * 0.06, t * 0.04));
                float n2 = Noise(uv * _NoiseScale * 2.3 + float2(0.37 - t * 0.09, t * 0.11));
                float n = saturate(n1 * n2 * 2);

                float heat = smoothstep(_CrackLow, _CrackHigh, n);
                float3 hot = lerp(_HotColor.rgb, _CoreColor.rgb, smoothstep(0.6, 1, heat));
                float pulse = 1 + _Pulse * sin(_Time.y * 3 + n * 6.28);
                float3 lava = lerp(_CrustColor.rgb, hot * _Intensity * pulse, heat);

                float lavaMask = smoothstep(_LavaRadius + 0.04, _LavaRadius - 0.04, rj);

                // 그을린 고리 : 검게 탄 바닥 + 용암 쪽 가장자리만 달아오름 + 드문드문 불씨
                float ringMask = smoothstep(_RingRadius, _RingRadius - 0.12, rj);
                float glow = exp(-pow((rj - _LavaRadius) / _GlowWidth, 2));
                float ember = smoothstep(0.78, 0.9, n1) * (1 - lavaMask);
                float3 scorch = _ScorchColor.rgb + _GlowColor.rgb * _Intensity * (glow * 0.8 + ember * 0.5);

                float3 color = lerp(scorch, lava, lavaMask);
                float alpha = max(lavaMask, ringMask * _RingAlpha);

                return float4(color, alpha * _Alpha * side * heightFade); // [변경] 정점 색 → _Alpha · 벽면 · 상자 끝
            }
            ENDHLSL
        }
    }
}

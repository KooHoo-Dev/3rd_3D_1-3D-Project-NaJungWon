// 새로 추가 : 보스 화염 공격이 지나간 바닥 (불이 번짐 → 숯불 → 검게 식음 → 사라지며 원상복구)
//  - BurningShader(코알 쉐이더)의 원리를 바닥 판에 옮긴 것 : 마스크 텍스처(R 숯 색 · G 불씨 · B 번짐 노이즈) + StartBurning / StopBurning 두 값
//  - [변경] 바닥에 눕힌 판 → 범위표시와 같은 박스 투영 (RangeIndicatorCommon) : 범위를 감싸는 상자를 그리며 깊이 텍스처로 실제 바닥을 복원해
//           울퉁불퉁한 바닥 · 경사 위에 그대로 붙는다 (허공에 뜨지 않음). 그릴 레이어(_LayerMask) 표면에만, 벽면은 _SideFade로 숨긴다
//  - 상자 안 바닥 좌표를 미터로 바꿔 공격 범위 모양(원 · 부채꼴 · 직선) 안 + _Margin(±)까지만 그린다
//  - 값은 BossBurnScar 컴포넌트가 MaterialPropertyBlock으로 넣는다 (판마다 모양 · 진행도가 다르다)
//      _Spread       0 → 1 : 시작점(원 중심 · 부채꼴 꼭짓점 · 직선 시작)에서 바깥으로 불이 번진다
//      _StartBurning 0 → 1 : 그을림 → 숯 + 갈라진 틈 불빛
//      _StopBurning  0 → 1 : 불빛이 꺼지고 검게 식으며 재가 앉는다
//      _Fade         0 → 1 : 노이즈 모양으로 조각조각 사라진다 (바닥이 원래대로)
//  - [변경] 색은 마스크 숯 무늬(나무 질감) 대신 실제 바닥 색(_CameraOpaqueTexture)을 그을리고 검게 만든다 → 바닥 텍스처가 그대로 탄다
//           URP 에셋의 Opaque Texture가 켜져 있어야 한다 (PC_RPAsset 켜짐). 마스크는 번짐 노이즈(B) · 틈 불빛(G)에만 쓴다
Shader "PROJECT3D/BossBurnScar"
{
    Properties
    {
        // 마스크는 데이터라 sRGB 끔, Wrap Repeat (에디터 메뉴가 그렇게 복사한다)
        [NoScaleOffset] _MaskTex ("숯 마스크 (R 숯 · G 불씨 · B 노이즈)", 2D) = "white" {}
        _MaskScale   ("마스크 크기 (1미터당 반복)", Range(0.05, 1)) = 0.25

        [Header(Color)]
        // [변경] 색 대신 바닥 색에 곱하는 값 (바닥 텍스처 무늬는 그대로 남는다)
        _ScorchTint  ("그을림 (바닥 색에 곱함)", Color) = (0.5, 0.36, 0.26, 1)
        _CoalTint    ("숯 (바닥 색에 곱함)", Color) = (0.3, 0.23, 0.19, 1) // [변경] 0.12 흑백 → 바닥 무늬가 보이게 덜 어둡게
        _AshTint     ("재 (바닥 밝기에 곱함, 흑백)", Color) = (0.45, 0.43, 0.41, 1)
        [HDR] _EmberColor ("틈 불빛 색", Color) = (4, 1.1, 0.15, 1)
        [HDR] _FrontColor ("번지는 불 앞쪽 색", Color) = (6, 1.6, 0.2, 1)
        _Opacity     ("진하기", Range(0, 1)) = 1

        [Header(Shape (BossBurnScar sets these))]
        _Shape       ("모양 (0 원 · 1 부채꼴 · 2 직선)", Float) = 0
        _ShapeSize   ("크기 (x 반경 또는 길이 · y 부채꼴 반각(라디안) 또는 직선 반폭)", Vector) = (3, 0.6, 0, 0)
        _Bounds      ("판 범위 (xy 최소 · zw 크기, 미터)", Vector) = (-3, -3, 6, 6)
        _HeightLimit ("높이 제한 (스크립트가 넣음. 시작 아래 · 위, 끝 아래 · 위)", Vector) = (-100000, 100000, -100000, 100000) // 새로 추가
        _Margin      ("범위 밖으로 번지는 정도 (미터, ±)", Float) = 0.6
        _LayerMask   ("그릴 레이어 (Ground + Obstacle)", Integer) = 3072 // [변경] 1024 → 3072 : 장애물 위에도 탄다
        _SideFade    ("벽면 숨김 기준 (0 = 끔)", Range(0, 1)) = 0.35

        [Header(Progress (BossBurnScar sets these))]
        _Spread       ("번짐", Range(0, 1)) = 1
        _StartBurning ("타기", Range(0, 1)) = 1
        _StopBurning  ("식기", Range(0, 1)) = 0
        _Fade         ("사라짐", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-20" "RenderPipeline" = "UniversalPipeline" } // [변경] 범위표시(Transparent)보다 먼저 → 범위표시가 위에

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            // 알파 혼합 : 바닥을 검게 덮어야 해서 더하기가 아니라 알파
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl" // [변경] 바닥 색 읽기

            TEXTURE2D(_MaskTex);
            SAMPLER(sampler_MaskTex);

            CBUFFER_START(UnityPerMaterial)
                float _MaskScale;
                float4 _ScorchTint; // [변경] 색 → 바닥 색에 곱하는 값
                float4 _CoalTint;
                float4 _AshTint;
                float4 _EmberColor;
                float4 _FrontColor;
                float _Opacity;
                float _Shape;
                float4 _ShapeSize;
                float4 _Bounds;
                float4 _HeightLimit; // 새로 추가
                float _Margin;
                float _Spread;
                float _StartBurning;
                float _StopBurning;
                float _Fade;
                int _LayerMask;
                float _SideFade;
            CBUFFER_END

            float4 Mask(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_MaskTex, sampler_MaskTex, uv, 0); // [변경] 분기 안에서 읽으므로 밉맵 0 고정 (범위표시와 같음)
            }

            // 모양 경계까지 거리 (미터. 안쪽 음수 · 바깥 양수). p.x = 오른쪽, p.y = 앞쪽, 원점 = 원 중심 / 부채꼴 꼭짓점 / 직선 시작
            float ShapeDistance(float2 p)
            {
                float r = length(p);
                if (_Shape < 0.5) return r - _ShapeSize.x; // 원

                if (_Shape < 1.5) // 부채꼴 : 반경 밖 거리와 각도 밖 거리(호 길이) 중 큰 것
                {
                    float angle = abs(atan2(p.x, p.y));
                    return max(r - _ShapeSize.x, (angle - _ShapeSize.y) * r);
                }

                // 직선 : 앞쪽 0 ~ 길이, 좌우 반폭
                return max(abs(p.x) - _ShapeSize.y, max(-p.y, p.y - _ShapeSize.x));
            }

            float4 frag(RangeVaryings input) : SV_Target
            {
                // [변경] 이 픽셀에 보이는 실제 바닥 → 상자 기준 좌표 (상자 = 한 변 1인 Cube, 안쪽 -0.5 ~ 0.5)
                RangeSurface surface = GetRangeSurface(input);
                float upFacing = GetRangeUpFacing(surface);
                float3 local = TransformWorldToObject(surface.positionWS);
                if (any(abs(local) > 0.5) || !IsRangeLayer(surface, _LayerMask)) return 0;

                float side = _SideFade > 0.0 ? smoothstep(_SideFade - 0.15, _SideFade + 0.05, upFacing) : 1.0; // 벽면 숨김
                float heightFade = smoothstep(0.5, 0.4, abs(local.y)); // 상자 위아래 끝에서 부드럽게
                float2 uv = local.xz + 0.5;

                float2 p = _Bounds.xy + uv * _Bounds.zw; // 바닥 위 좌표 (미터)

                // 새로 추가 : 높이 제한 (시작 → 끝으로 이어진다. 브레스 줄기처럼 멀수록 낮아지는 범위 밖 바닥은 안 탄다)
                float limitT = saturate((_Shape > 1.5 ? p.y : length(p)) / max(_ShapeSize.x, 1e-4));
                float limitMin = lerp(_HeightLimit.x, _HeightLimit.z, limitT);
                float limitMax = lerp(_HeightLimit.y, _HeightLimit.w, limitT);
                if (surface.positionWS.y < limitMin || surface.positionWS.y > limitMax) return 0;
                float2 maskUV = p * _MaskScale;
                float4 mask = Mask(maskUV);
                float bigNoise = Mask(maskUV * 0.35 + 0.37).b; // 가장자리 · 번짐 앞쪽을 흔드는 큰 노이즈

                // 범위 안 + _Margin(±) : 가장자리가 노이즈로 들쭉날쭉 (범위를 크게 넘지 않는다)
                float edge = ShapeDistance(p) - _Margin * (bigNoise * 2 - 1);
                float inside = smoothstep(0.15, -0.15, edge);

                // 번짐 : 시작점에서 바깥(직선은 앞)으로. 앞쪽이 노이즈로 들쭉날쭉
                float maxDistance = _ShapeSize.x + _Margin; // 반경 또는 길이 + 여유
                float along = (_Shape > 1.5 ? p.y : length(p)) + (mask.b - 0.5) * 1.2;
                float front = _Spread * (maxDistance + 1.2);
                float reached = smoothstep(front, front - 0.6, along);
                float frontGlow = exp(-pow((along - front) / 0.45, 2)) * (1 - step(0.999, _Spread));

                // 사라짐 : 노이즈가 낮은 곳부터 조각조각
                float keep = smoothstep(_Fade - 0.06, _Fade + 0.06, mask.b * 0.9 + 0.05);

                // [변경] 색 : 이 픽셀의 실제 바닥 색을 그을림 → 숯으로 (StartBurning). 바닥 텍스처 무늬가 그대로 남는다
                float3 ground = SampleSceneColor(surface.uv);
                float luma = dot(ground, float3(0.299, 0.587, 0.114)); // 바닥 밝기 (흑백 숯 · 재에 무늬를 남긴다)
                // [변경] 숯 : 흑백만 쓰면 바닥 무늬가 뭉개진다 → 바닥 색을 35% 남겨 텍스처 무늬 + 탄 색
                float3 coal = lerp(luma.xxx, ground, 0.35) * _CoalTint.rgb;
                float3 color = lerp(ground * _ScorchTint.rgb, coal, _StartBurning);

                // 재 : 식을수록 큰 노이즈 얼룩으로 회색 재가 앉는다
                float ash = saturate(smoothstep(0.35, 0.75, bigNoise) * _StopBurning);
                color = lerp(color, (0.3 + luma) * _AshTint.rgb, ash * 0.6);

                // 틈 불빛 : 타는 동안만 (StartBurning × (1 - StopBurning))
                // [변경] 나무 숯 무늬(R)를 쓰면 나무껍질 격자가 빛나 바닥과 안 어울린다 → 번짐 노이즈(B)의 어두운 줄기 = 갈라진 틈
                //        두 크기로 겹쳐 굵은 틈 + 잔 틈, 불씨(G)를 천천히 흘려 깜빡인다
                float veinBig   = smoothstep(0.16, 0.04, Mask(maskUV * 0.6 + 0.21).b);
                float veinSmall = smoothstep(0.14, 0.04, mask.b) * 0.6;
                float flow = Mask(maskUV * 0.8 + float2(_Time.y * 0.12, _Time.y * 0.05)).g;
                float crack = saturate(max(veinBig, veinSmall) * (0.4 + flow * 1.6));
                float fire = _StartBurning * (1 - _StopBurning);
                float3 emission = _EmberColor.rgb * crack * fire;

                // 번지는 불 앞쪽 띠
                emission += _FrontColor.rgb * frontGlow * inside;

                float alpha = inside * reached * keep * _Opacity;
                return float4(color + emission, saturate(alpha + frontGlow * inside * 0.5 * keep) * side * heightFade);
            }
            ENDHLSL
        }
    }
}

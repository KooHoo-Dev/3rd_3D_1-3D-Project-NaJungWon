// 새로 추가 : UNI VFX 'UNI-Masked' 셰이더 그래프를 파티클(Shuriken)용으로 옮긴 셰이더 (VFX Graph 없이 동작)
//  - 원본 그래프 계산을 그대로 따른다
//    메인 텍스처 : 시간에 따라 흐르고(_MainSpeed) 노이즈로 UV가 일렁인다
//    마스크 텍스처 : 플립북(가로 x 세로 칸) 중 한 칸을 쓰고, 노이즈로 일렁인다
//    Disappear : 0 = 다 보임 → 1 = 다 사라짐 (부드럽게 옅어지다가 계단식으로 갉아먹히며 사라진다)
//    테두리 : 사각형 가장자리를 둥글게 지운다 (원본의 Rotate + Saturation(0) 계산 그대로)
//  - 파티클마다 다른 값은 Custom Vertex Stream으로 받는다
//    Color     : rgb = 수명에 따른 색 (HDR 세기는 _TintColor에 곱해서 넣는다), a = Alpha Multiplier
//    Custom1.x : Disappear (Custom Data 커브)
//    Custom1.y : 마스크 플립북 칸 번호 (Custom Data 랜덤)
//  - 스트림 순서 : Position, (Normal), Color, UV, Custom1.xyzw → TEXCOORD0.xy = UV, TEXCOORD0.zw = Custom1.xy
Shader "PROJECT3D/UniVfx/Masked"
{
    Properties
    {
        [Header(Main Texture)]
        _MainTex ("메인 텍스처", 2D) = "white" {}
        [HDR] _TintColor ("색 세기 (HDR)", Color) = (1, 1, 1, 1)
        _MainSpeed ("흐르는 속도 (XY)", Vector) = (0, 3, 0, 0)
        _MainOffset ("UV 오프셋 (XY)", Vector) = (0, 0, 0, 0)
        _MainNoiseScale ("UV 일렁임 노이즈 크기", Float) = 30
        _MainNoiseMinMax ("UV 일렁임 범위 (XY)", Vector) = (0.45, 0.55, 0, 0)

        [Header(Mask Texture)]
        _MaskTex ("마스크 텍스처 (플립북)", 2D) = "white" {}
        _FlipbookSize ("플립북 칸 수 (가로 X, 세로 Y)", Vector) = (2, 2, 0, 0)
        [Toggle] _DistortionOn ("마스크 일렁임 켜기", Float) = 1
        _DistortionScale ("마스크 일렁임 노이즈 크기", Float) = 10
        _DistortionMinMax ("마스크 일렁임 범위 (XY)", Vector) = (0.45, 0.55, 0, 0)
        _DistortionSpeed ("일렁임 흐름 배율", Float) = 0.65
        [Toggle] _HideBorders ("테두리 지우기", Float) = 1

        [Header(Blend)]
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5  // SrcAlpha
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 1  // One (더하기). 반투명은 10 (OneMinusSrcAlpha)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_MaskTex); SAMPLER(sampler_MaskTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _TintColor;
                float4 _MainSpeed;
                float4 _MainOffset;
                float _MainNoiseScale;
                float4 _MainNoiseMinMax;
                float4 _FlipbookSize;
                float _DistortionOn;
                float _DistortionScale;
                float4 _DistortionMinMax;
                float _DistortionSpeed;
                float _HideBorders;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR;
                float4 uv         : TEXCOORD0; // xy = UV, zw = Custom1.xy
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color      : COLOR;
                float4 uv         : TEXCOORD0;
            };

            // 셰이더 그래프 Simple Noise (값 노이즈 3옥타브, 0 ~ 0.875)
            float RandomValue(float2 uv)
            {
                return frac(sin(dot(uv, float2(12.9898, 78.233))) * 43758.5453);
            }

            float ValueNoise(float2 uv)
            {
                float2 i = floor(uv);
                float2 f = frac(uv);
                f = f * f * (3.0 - 2.0 * f);
                float r0 = RandomValue(i);
                float r1 = RandomValue(i + float2(1, 0));
                float r2 = RandomValue(i + float2(0, 1));
                float r3 = RandomValue(i + float2(1, 1));
                return lerp(lerp(r0, r1, f.x), lerp(r2, r3, f.x), f.y);
            }

            float SimpleNoise(float2 uv, float scale)
            {
                float t = 0;
                t += ValueNoise(uv * scale)        * 0.125;
                t += ValueNoise(uv * scale * 0.5)  * 0.25;
                t += ValueNoise(uv * scale * 0.25) * 0.5;
                return t;
            }

            // 셰이더 그래프 Flipbook (Invert Y : 0번 칸 = 왼쪽 위)
            float2 Flipbook(float2 uv, float width, float height, float tile)
            {
                tile = floor(fmod(tile + 0.00001, width * height));
                float2 tileCount = float2(1.0, 1.0) / float2(width, height);
                float row = floor((tile + 0.5) * tileCount.x);
                float tileX = tile - width * row;
                float tileY = height - (row + 1);
                return (uv + float2(tileX, tileY)) * tileCount;
            }

            // 원본의 테두리 계산 : x * 2 → (0.5, 1.145) 기준 180도 회전 → 채도 0(휘도) → 곱하기
            float BorderMask(float x)
            {
                float x2 = x * 2;
                float2 rotated = float2(1.0, 2.29) - x2;
                float luma = dot(float3(rotated, 0), float3(0.2126729, 0.7151522, 0.0721750));
                return x2 * luma;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv.xy;
                float disappear = input.uv.z;
                float flipIndex = input.uv.w;

                // 메인 텍스처 : 흐름 + 노이즈 일렁임
                float2 scroll = _Time.y * _MainSpeed.xy;
                float2 noiseOffset = scroll * _DistortionSpeed;
                float mainNoise = lerp(_MainNoiseMinMax.x, _MainNoiseMinMax.y, SimpleNoise(uv + noiseOffset, _MainNoiseScale)) * 2;
                float2 mainUV = mainNoise * uv + scroll + _MainOffset.xy;
                float4 mainSample = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, mainUV);

                // 마스크 : 플립북 칸 + 노이즈 일렁임
                float2 flipUV = Flipbook(uv, _FlipbookSize.x, _FlipbookSize.y, flipIndex);
                float maskNoise = lerp(_DistortionMinMax.x, _DistortionMinMax.y, SimpleNoise(uv + noiseOffset, _DistortionScale)) * 2;
                float2 maskUV = _DistortionOn > 0.5 ? maskNoise * flipUV : flipUV;
                float mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, maskUV).r;

                // Disappear : 부드럽게 옅어짐(soft)과 계단식 갉아먹힘(hard)을 섞는다
                float value = mainSample.a * mask;
                float soft = lerp(value, 0, disappear / 0.65);
                float hardMax = lerp(1, 0, (clamp(disappear, 0.5, 1) - 0.35) / 0.65);
                float hard = clamp(step(lerp(0.1, 0.95, disappear), value), 0, hardMax);
                float alpha = lerp(soft, hard, disappear) * input.color.a;

                if (_HideBorders > 0.5)
                    alpha *= BorderMask(uv.x) * BorderMask(uv.y);

                float3 color = mainSample.rgb * input.color.rgb * _TintColor.rgb;
                return half4(color, saturate(alpha));
            }
            ENDHLSL
        }
    }
}

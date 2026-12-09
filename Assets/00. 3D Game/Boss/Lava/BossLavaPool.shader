// 새로 추가 : 보스 용암 장판 (바닥에 눕힌 원 한 장)
//  - 가운데 : 흐르는 노이즈 두 층을 곱해 검은 껍질 사이로 빛나는 용암 (노이즈 불꽃과 같은 원리, 위로 대신 옆으로 천천히 흐른다)
//  - 바깥   : 폭발 뒤에 남은 그을린 원 (검게 탄 고리 + 용암 쪽 가장자리만 붉게 달아오름 + 불씨 점)
//  - 정점 색(파티클 Start Color / Color over Lifetime)을 곱한다 → 파티클 알파로 나타났다 사라진다
//  - 파티클 Render Mode = Horizontal Billboard 로 바닥에 눕혀 쓴다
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
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            // 알파 혼합 : 그을린 원은 바닥을 어둡게 덮어야 해서 더하기가 아니라 알파
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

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
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            float Noise(float2 uv)
            {
                return SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, uv).r;
            }

            float4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float t = _Time.y * _FlowSpeed;

                // 원 중심 기준 좌표 (가장자리 = 반지름 1)
                float2 p = i.uv * 2 - 1;
                float r = length(p);

                // 가장자리를 노이즈로 흔들어 매끈한 원이 아니게
                float jitter = (Noise(i.uv * 1.3 + 0.71) - 0.5) * _EdgeJitter;
                float rj = r + jitter;

                // 용암 : 두 층의 화면 속도 · 방향을 다르게 흘려 곱한다 (계속 모양이 바뀌며 끓는다)
                float n1 = Noise(i.uv * _NoiseScale + float2(t * 0.06, t * 0.04));
                float n2 = Noise(i.uv * _NoiseScale * 2.3 + float2(0.37 - t * 0.09, t * 0.11));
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

                return float4(color * i.color.rgb, alpha * i.color.a);
            }
            ENDHLSL
        }
    }
}

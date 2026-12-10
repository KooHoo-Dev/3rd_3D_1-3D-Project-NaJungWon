// 새로 추가 : 발악 페이즈 드래곤 몸의 용암 빛 (원래 머티리얼 위에 빛만 더한다 → 원래 모습은 그대로)
//  - 용암 틈 : 드래곤 원래 발광 맵(T_VolcanoDragon_Emissive)을 다시 읽어 더 붉고 밝게, 몸을 따라 맥박치듯 일렁인다
//  - 검은 비늘 : 비늘 사이로 열기가 비치듯 아주 옅은 붉은빛 + 몸 윤곽(가장자리)이 달아오른다
//  - 더하기(One One)라 어두워지거나 색이 덮이지 않는다. _Glow 0이면 아무것도 안 더해진다
//  - _Glow는 BossRageGlow가 MaterialPropertyBlock으로 넣는다 (발악 진입 0 → 1, 사망 1 → 0)
Shader "PROJECT3D/BossRageGlow"
{
    Properties
    {
        [NoScaleOffset] _EmissionMap ("용암 발광 맵 (드래곤 원래 발광 맵)", 2D) = "black" {}

        [Header(Lava)]
        [HDR] _LavaColor  ("용암 틈 더할 빛", Color) = (2.2, 0.45, 0.06, 1)
        _LavaPulse  ("용암 일렁임 세기", Range(0, 1)) = 0.4

        [Header(Scale)]
        [HDR] _ScaleColor ("비늘 열기 빛 (아주 옅게)", Color) = (0.12, 0.015, 0, 1)
        [HDR] _RimColor   ("가장자리 불빛", Color) = (0.9, 0.18, 0.02, 1)
        _RimPower   ("가장자리 불빛 좁기", Range(0.5, 8)) = 3.5

        [Header(Pulse)]
        _PulseSpeed ("일렁임 속도", Float) = 2
        _PulseScale ("일렁임 물결 촘촘함 (UV)", Float) = 12

        [Header(Progress (BossRageGlow sets this))]
        _Glow ("세기", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }

            Blend One One // 빛만 더한다
            ZWrite Off
            ZTest LEqual
            Offset -1, -1 // 같은 메시를 한 번 더 그리므로 몸 표면보다 살짝 앞으로
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_EmissionMap);
            SAMPLER(sampler_EmissionMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _LavaColor;
                float _LavaPulse;
                float4 _ScaleColor;
                float4 _RimColor;
                float _RimPower;
                float _PulseSpeed;
                float _PulseScale;
                float _Glow;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 viewDirWS  : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = input.uv;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.viewDirWS = GetWorldSpaceViewDir(positionWS);
                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                if (_Glow <= 0.001) return 0;

                // 용암 틈 : 원래 발광 맵 밝기만큼 (틈이 아닌 곳은 0)
                float3 lavaMap = SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.uv).rgb;
                float lava = saturate(max(lavaMap.r, max(lavaMap.g, lavaMap.b)));

                // 일렁임 : UV를 따라 흐르는 물결 (몸 부위마다 박자가 어긋나게)
                float wave = sin(_Time.y * _PulseSpeed + (input.uv.x + input.uv.y) * _PulseScale) * 0.5 + 0.5;
                float pulse = 1 - _LavaPulse + _LavaPulse * 2 * wave;

                float3 color = _LavaColor.rgb * lava * pulse;

                // 검은 비늘 : 용암이 아닌 곳에 아주 옅은 열기 + 가장자리 불빛
                float rim = pow(1 - saturate(dot(normalize(input.normalWS), normalize(input.viewDirWS))), _RimPower);
                color += (_ScaleColor.rgb * (0.7 + 0.3 * wave) + _RimColor.rgb * rim * (0.6 + 0.4 * wave)) * (1 - lava);

                return float4(color * _Glow, 0);
            }
            ENDHLSL
        }
    }
}

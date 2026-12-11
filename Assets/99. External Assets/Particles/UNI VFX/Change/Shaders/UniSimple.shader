// 새로 추가 : UNI VFX의 기본 출력(셰이더 그래프 없이 텍스처 x 색)을 파티클(Shuriken)용으로 옮긴 셰이더
//  - 색 = 텍스처 x 파티클 색 x _TintColor (HDR 세기는 _TintColor에 곱해서 넣는다)
//  - _ClipOn : 원본 Alpha Clipping. 알파가 문턱값보다 작으면 버린다 (문턱값 = Custom1.x 커브 → 수명 동안 점점 갉아먹힘)
//  - 플립북은 파티클 Texture Sheet Animation 모듈이 UV를 바꿔 준다
//  - 스트림 순서 : Position, Color, UV, Custom1.xyzw → TEXCOORD0.xy = UV, TEXCOORD0.zw = Custom1.xy
Shader "PROJECT3D/UniVfx/Simple"
{
    Properties
    {
        _MainTex ("텍스처", 2D) = "white" {}
        [HDR] _TintColor ("색 세기 (HDR)", Color) = (1, 1, 1, 1)
        [Toggle] _ClipOn ("알파 클리핑 (문턱값 = Custom1.x)", Float) = 0

        [Header(Blend)]
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 5  // SrcAlpha
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 1  // One (더하기). 반투명은 10 (OneMinusSrcAlpha)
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
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _TintColor;
                float _ClipOn;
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
                float4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv.xy);
                float alpha = tex.a * input.color.a;

                if (_ClipOn > 0.5)
                    clip(alpha - input.uv.z);

                return half4(tex.rgb * input.color.rgb * _TintColor.rgb, saturate(alpha));
            }
            ENDHLSL
        }
    }
}

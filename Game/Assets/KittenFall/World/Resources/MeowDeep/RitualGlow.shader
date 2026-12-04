Shader "MeowDeep/RitualGlow"
{
    // Additive light of the altar ritual. _Beam 1: a beam along the mesh's V, bright at its root and fading out,
    // with bands drifting up it and soft side edges along U. _Beam 0: the texture's alpha, such as a glyph or a halo.
    Properties
    {
        _MainTex ("Glyph", 2D) = "white" {}
        _Color ("Color", Color) = (1, .8, .45, 1)
        _Beam ("Beam", Float) = 0
        _Flow ("Flow", Float) = .6
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                float _Beam;
                float _Flow;
            CBUFFER_END

            struct Attributes
            {
                float3 position : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position = TransformObjectToHClip(input.position);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 color = _Color;
                if (_Beam > .5)
                {
                    float v = input.uv.y;
                    float side = 1.0 - abs(input.uv.x * 2.0 - 1.0);
                    float bands = .72 + .28 * sin((v * 9.0 - _Time.y * _Flow * 4.0) * 3.14159);
                    color.a *= smoothstep(0.0, .06, v) * pow(saturate(1.0 - v), 1.6) * smoothstep(0.0, .55, side) * bands;
                }
                else color.a *= SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, TRANSFORM_TEX(input.uv, _MainTex)).a;
                return color;
            }
            ENDHLSL
        }
    }
}

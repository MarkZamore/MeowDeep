
Shader "MeowDeep/NavigationPaw"
{
    Properties { _MainTex ("Paw", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            struct Attributes { float3 position : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 position : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.position = TransformObjectToHClip(input.position);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half2 mask = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).rg;
                half3 glow = lerp(half3(1.15, .45, .055), half3(2.4, 1.55, .55), mask.r);
                return half4(glow * (2.0h / 3.0h), max(mask.r, mask.g * .48) * input.color.a);
            }
            ENDHLSL
        }
    }
}

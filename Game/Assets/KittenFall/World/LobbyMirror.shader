Shader "MeowDeep/Lobby Mirror"
{
    Properties { _MainTex("Reflection", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MirrorU, _MirrorV;
            CBUFFER_END
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings result;
                float4 world = float4(TransformObjectToWorld(positionOS), 1);
                result.positionCS = TransformWorldToHClip(world.xyz);
                result.uv = float2(dot(world, _MirrorU), dot(world, _MirrorV));
                return result;
            }
            half4 Frag(Varyings input) : SV_Target { return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv); }
            ENDHLSL
        }
    }
}

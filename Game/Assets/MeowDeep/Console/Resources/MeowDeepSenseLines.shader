Shader "MeowDeep/Developer/Senses"
{
    SubShader
    {
        Tags {"RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline"}
        Pass
        {
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 vertex : POSITION; half4 color : COLOR; };
            struct Varyings { float4 clip : SV_POSITION; half4 color : COLOR; };
            Varyings Vertex(Attributes input)
            {
                Varyings o;
                o.clip = TransformObjectToHClip(input.vertex.xyz);
                o.color = input.color;
                return o;
            }
            half4 Fragment(Varyings input) : SV_Target { return input.color; }
            ENDHLSL
        }
    }
}

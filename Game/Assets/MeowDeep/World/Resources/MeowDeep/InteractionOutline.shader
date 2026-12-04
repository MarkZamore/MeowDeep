Shader "MeowDeep/InteractionOutline"
{
    Properties
    {
        _MeshCentre ("Mesh centre", Vector) = (0, 0, 0, 0)
        _Width ("Edge width in pixels", Float) = 1.5
        [HideInInspector] _ColorMask ("Color mask", Int) = 15
        [HideInInspector] _StencilTest ("Stencil test", Int) = 6
        [HideInInspector] _StencilPass ("Stencil pass", Int) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            ZWrite Off
            ColorMask [_ColorMask]
            Blend SrcAlpha OneMinusSrcAlpha
            Stencil
            {
                Ref 1
                ReadMask 1
                WriteMask 1
                Comp [_StencilTest]
                Pass [_StencilPass]
            }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MeshCentre;
                float _Width;
            CBUFFER_END

            float4 Vert(float3 position : POSITION) : SV_POSITION
            {
                float4 clip = TransformObjectToHClip(position);
                // Radial expansion keeps the splits of the hard-edged prop meshes joined.
                float3 radial = mul((float3x3)UNITY_MATRIX_MV, position - _MeshCentre.xyz);
                float2 pixelDirection = normalize(radial.xy + float2(1e-6, 0));
                clip.xy += pixelDirection * (2.0 * _Width / _ScaledScreenParams.xy) * clip.w;
                return clip;
            }

            half4 Frag() : SV_Target
            {
                return half4(0.84, 0.55, 0.23, 0.57);
            }
            ENDHLSL
        }
    }
}

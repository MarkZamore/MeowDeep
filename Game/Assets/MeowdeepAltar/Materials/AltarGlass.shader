Shader "Meowdeep/Altar Glass"
{
    Properties
    {
        _Tint ("Cool tint", Color) = (0.46, 0.65, 0.77, 1)
        _CenterOpacity ("Center opacity", Range(0, 1)) = 0.08
        _RimOpacity ("Rim opacity", Range(0, 1)) = 0.52
        _Roughness ("Reflection roughness", Range(0.02, 1)) = 0.22
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Name "AltarGlass"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Back
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _CenterOpacity;
                half _RimOpacity;
                half _Roughness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half outerSurface : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                // The open dome is hollow. Suppress the rear inner shell to avoid double blending.
                output.outerSurface = dot(input.normalOS.xz, input.positionOS.xz);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(input.outerSurface + 0.002h);
                half3 normal = normalize(input.normalWS);
                half3 viewDirection = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half fresnel = pow(1.0h - saturate(dot(normal, viewDirection)), 3.0h);
                half3 reflection = GlossyEnvironmentReflection(
                    reflect(-viewDirection, normal), input.positionWS, _Roughness, 1.0h,
                    GetNormalizedScreenSpaceUV(input.positionCS));
                Light mainLight = GetMainLight();
                half3 halfway = SafeNormalize(viewDirection + mainLight.direction);
                half highlight = pow(saturate(dot(normal, halfway)), lerp(120.0h, 12.0h, _Roughness));
                half3 color = _Tint.rgb * 0.60h + min(reflection, 1.8h) * 0.52h;
                color += min(mainLight.color, 1.4h) * highlight * 0.65h;
                half opacity = saturate(lerp(_CenterOpacity, _RimOpacity, fresnel) + highlight * 0.24h);
                return half4(MixFog(color, input.fogFactor), opacity);
            }
            ENDHLSL
        }
    }
    FallBack Off
}


Shader "MeowDeep/Ciel nocturne"
{
    Properties
    {
        _Horizon ("Horizon", Color) = (.18,.21,.24,1)
        _Zenith ("Zenith", Color) = (.025,.044,.081,1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Horizon, _Zenith;
            CBUFFER_END
            struct Varyings { float4 clip:SV_POSITION; float3 direction:TEXCOORD0; };
            Varyings Vert(float3 position:POSITION)
            {
                Varyings o;
                o.clip=TransformObjectToHClip(position);
                o.direction=position;
                return o;
            }
            half4 Frag(Varyings input):SV_Target
            {
                float3 n=normalize(input.direction);
                float height=saturate(n.y);
                float horizon=exp(-5*height);
                half3 sky=lerp(_Zenith.rgb,_Horizon.rgb,horizon);
                // A bed of distant cloud breaks the perfect horizontal gradient.
                float clouds=sin(n.x*12+n.z*3)+sin(n.z*17-n.x*8+n.y*24);
                sky*=.91+.045*clouds*horizon;
                float ridge=.009*sin(atan2(n.z,n.x)*13)+.006*sin(atan2(n.z,n.x)*27);
                sky=lerp(sky*.22,sky,smoothstep(ridge-.005,ridge+.009,n.y));
                return half4(sky,1);
            }
            ENDHLSL
        }
    }
}

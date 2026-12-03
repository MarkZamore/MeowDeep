Shader "MeowDeep/Low mist"
{
    Properties
    {
        _MistColor ("Scattered light", Color) = (.35,.43,.46,1)
        _Density ("Extinction per metre", Float) = .11
        _BoundsLow ("Minimum", Vector) = (-10,-.1,-10,0)
        _BoundsHigh ("Maximum", Vector) = (10,.7,10,0)
        _Seed ("Floor variation", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent-100" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Air near the floor"
            Cull Front ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _MistColor;
                float4 _BoundsLow, _BoundsHigh;
                float _Density, _Seed;
            CBUFFER_END
            struct Varyings { float4 clip:SV_POSITION; float3 position:TEXCOORD0; };
            Varyings Vert(float3 pos:POSITION)
            {
                Varyings o;
                o.position=TransformObjectToWorld(pos);
                o.clip=TransformWorldToHClip(o.position);
                return o;
            }
            half4 Frag(Varyings i):SV_Target
            {
                float3 eye=GetCameraPositionWS();
                float3 ray=normalize(i.position-eye);
                if (unity_OrthoParams.w > .5)
                {
                    ray=-UNITY_MATRIX_V[2].xyz;
                    eye=i.position-ray*dot(i.position-eye,ray);
                }
                float3 inverse=(step(0,ray)*2-1)/max(abs(ray),.00001);
                float3 a=(_BoundsLow.xyz-eye)*inverse, b=(_BoundsHigh.xyz-eye)*inverse;
                float3 enter=min(a,b), leave=max(a,b);
                float nearPlane=max(0,max(enter.x,max(enter.y,enter.z)));
                float farPlane=min(leave.x,min(leave.y,leave.z));
                float2 uv=GetNormalizedScreenSpaceUV(i.clip);
                float depth=SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    depth=lerp(UNITY_NEAR_CLIP_VALUE,1,depth);
                #endif
                float3 surface=ComputeWorldSpacePosition(uv,depth,UNITY_MATRIX_I_VP);
                farPlane=min(farPlane,dot(surface-eye,ray));
                float span=max(0,farPlane-nearPlane);
                if(span < .003) discard;
                float stepLength=span/8.0, fog=0;
                float2 drift=float2(_Time.y*.09+_Seed,_Time.y*-.056);
                [unroll] for(int s=0;s<8;s++)
                {
                    float3 p=eye+ray*(nearPlane+(s+.5)*stepLength);
                    float2 q=p.xz+drift;
                    float folds=sin(q.x*.64+sin(q.y*.63))*.13+sin(q.y*.83-q.x*.31)*.1;
                    float h=saturate((p.y-_BoundsLow.y)/max(.01,_BoundsHigh.y-_BoundsLow.y));
                    float layer=1-smoothstep(.08+folds,.88+folds,h);
                    float patches=.50+.24*sin(q.x*.42+q.y*.16)+.16*sin(q.y*.53+q.x*.11);
                    fog+=layer*patches;
                }
                half alpha=min(.39,1-exp(-fog*stepLength*_Density));
                return half4(_MistColor.rgb,alpha);
            }
            ENDHLSL
        }
    }
}

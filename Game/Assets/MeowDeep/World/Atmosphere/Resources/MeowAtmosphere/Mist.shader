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
            // The integral of smoothstep(e0, e1, h) over h, so a segment's mean density needs no samples in height.
            float Rise(float h, float e0, float e1)
            {
                float w=e1-e0, x=saturate((h-e0)/w);
                return w*x*x*x*(1-.5*x)+max(0,h-e1);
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
                // Rays that miss the layer leave before reading the depth.
                if (farPlane-nearPlane < .003) discard;
                float2 uv=GetNormalizedScreenSpaceUV(i.clip);
                float depth=SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    depth=lerp(UNITY_NEAR_CLIP_VALUE,1,depth);
                #endif
                float3 surface=ComputeWorldSpacePosition(uv,depth,UNITY_MATRIX_I_VP);
                farPlane=min(farPlane,dot(surface-eye,ray));
                float span=max(0,farPlane-nearPlane);
                if(span < .003) discard;
                // The height profile is integrated exactly within each segment and the slow drifting folds are read
                // at its middle, so short rays need two or three segments for the accuracy of eight point samples.
                int segments=(int)clamp(ceil(span/.75),2,8);
                float segment=span/segments, thickness=max(.01,_BoundsHigh.y-_BoundsLow.y);
                float heightStep=ray.y*segment/thickness;
                float h0=(eye.y+ray.y*nearPlane-_BoundsLow.y)/thickness;
                float2 drift=float2(_Time.y*.09+_Seed,_Time.y*-.056);
                float2 q=eye.xz+ray.xz*(nearPlane+.5*segment)+drift, qStep=ray.xz*segment;
                float fog=0;
                [loop] for(int s=0;s<segments;s++)
                {
                    float folds=sin(q.x*.64+sin(q.y*.63))*.13+sin(q.y*.83-q.x*.31)*.1;
                    float patches=.50+.24*sin(q.x*.42+q.y*.16)+.16*sin(q.y*.53+q.x*.11);
                    float e0=.08+folds, e1=.88+folds, h1=h0+heightStep;
                    float risen=abs(heightStep) < .001 ? smoothstep(e0,e1,h0+.5*heightStep)
                        : (Rise(h1,e0,e1)-Rise(h0,e0,e1))/heightStep;
                    fog+=(1-risen)*patches;
                    h0=h1; q+=qStep;
                }
                half alpha=min(.39,1-exp(-fog*segment*_Density));
                return half4(_MistColor.rgb,alpha);
            }
            ENDHLSL
        }
    }
}

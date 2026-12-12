Shader "Training/MonitorImageDisplay"
{
    Properties
    {
        _Picture ("Picture", 2D) = "black" {}
        _VisibleFraction ("Picture Size and Vertical Center", Vector) = (1, 1, 0.5, 0)
        _Countdown ("Countdown", Range(0, 1)) = 0
        _ScreenUv ("Screen UV Origin and Scale", Vector) = (0, 0, 1, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Pass
        {
            Name "Screen"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Picture);
            SAMPLER(sampler_Picture);
            CBUFFER_START(UnityPerMaterial)
                float4 _VisibleFraction;
                float4 _ScreenUv;
                float _Countdown;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = (input.uv - _ScreenUv.xy) * _ScreenUv.zw;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                if (_Countdown <= 0.0)
                    return half4(0.0h, 0.0h, 0.0h, 1.0h);

                float2 center = float2(0.5, _VisibleFraction.z);
                float2 uv = (input.uv - center) / _VisibleFraction.xy + 0.5;
                half4 picture = SAMPLE_TEXTURE2D(_Picture, sampler_Picture, saturate(uv));
                half inside = all(uv >= 0.0) && all(uv <= 1.0) ? 1.0h : 0.0h;

                // In picture UV space, the line starts at the left edge and loses width from the right.
                // Set its gap and thickness in screen UV space so they stay constant across image formats.
                float belowPicture = -uv.y * _VisibleFraction.y;
                float2 lineDistance = float2(min(uv.x, _Countdown - uv.x),
                    min(belowPicture - 0.009, 0.015 - belowPicture));
                float2 antialias = clamp(float2(fwidth(uv.x), fwidth(belowPicture)) * 0.5, 0.00001, 0.003);
                float2 edges = smoothstep(-antialias, antialias, lineDistance);
                half lineCoverage = edges.x * edges.y;
                return half4(lerp(picture.rgb * picture.a * inside, half3(1.0h, 1.0h, 1.0h), lineCoverage), 1.0h);
            }
            ENDHLSL
        }
    }
}

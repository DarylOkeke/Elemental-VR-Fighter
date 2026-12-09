Shader "Gio/WaterSatchelGlowOutline"
{
    Properties
    {
        _OutlineColor ("Glow Outline Color", Color) = (0.20, 0.85, 1.0, 0.90)
        _RimColor ("Inner Fresnel Rim Color", Color) = (0.45, 0.94, 1.0, 0.55)
        _OutlineWidth ("Outline Thickness", Range(0.001, 0.04)) = 0.012
        _FresnelPower ("Fresnel Tightness", Range(1.0, 6.0)) = 2.6
        _GlowIntensity ("Glow Brightness", Range(0.5, 4.0)) = 1.8
        _PulseSpeed ("Pulse Speed", Float) = 3.2
        _PulseMin ("Pulse Min", Range(0.2, 1.0)) = 0.65
        _PulseMax ("Pulse Max", Range(0.5, 1.5)) = 1.15
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+10"
            "RenderPipeline" = "UniversalPipeline"
        }

        // Pass 1: Pulsing extruded glowing outline silhouette (inverted hull)
        Pass
        {
            Name "SatchelOutlinePass"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                half4 _RimColor;
                float _OutlineWidth;
                float _FresnelPower;
                float _GlowIntensity;
                float _PulseSpeed;
                float _PulseMin;
                float _PulseMax;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float pulse = lerp(_PulseMin, _PulseMax, 0.5 + 0.5 * sin(_Time.y * _PulseSpeed));
                float3 expandedOS = IN.positionOS.xyz + normalize(IN.normalOS) * (_OutlineWidth * lerp(0.92, 1.08, pulse - _PulseMin));

                OUT.positionHCS = TransformObjectToHClip(expandedOS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float pulse = lerp(_PulseMin, _PulseMax, 0.5 + 0.5 * sin(_Time.y * _PulseSpeed));
                half3 col = _OutlineColor.rgb * (_GlowIntensity * pulse);
                half alpha = saturate(_OutlineColor.a * pulse);
                return half4(col, alpha);
            }
            ENDHLSL
        }

        // Pass 2: Soft Fresnel rim glow wrapping the front edges of the satchel
        Pass
        {
            Name "SatchelFresnelRimPass"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite Off
            Blend SrcAlpha One

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                half4 _RimColor;
                float _OutlineWidth;
                float _FresnelPower;
                float _GlowIntensity;
                float _PulseSpeed;
                float _PulseMin;
                float _PulseMax;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                OUT.posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionHCS = TransformWorldToHClip(OUT.posWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 n = normalize(IN.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(IN.posWS));
                float fresnel = pow(saturate(1.0 - abs(dot(n, v))), _FresnelPower);

                float pulse = lerp(_PulseMin, _PulseMax, 0.5 + 0.5 * sin(_Time.y * _PulseSpeed));
                half3 col = _RimColor.rgb * (_GlowIntensity * pulse);
                half alpha = saturate(fresnel * _RimColor.a * pulse);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
Shader "Gio/ElementalWaterCore"
{
    Properties
    {
        _DeepColor ("Deep Water Color", Color) = (0.04, 0.28, 0.58, 0.88)
        _ShallowColor ("Shallow / Rim Color", Color) = (0.28, 0.78, 0.98, 0.92)
        _FoamColor ("Specular / Foam Highlight", Color) = (0.85, 0.97, 1.0, 1.0)
        _WaveSpeed ("Ripple Speed", Range(0.0, 8.0)) = 2.8
        _WaveScale ("Ripple Scale", Range(1.0, 15.0)) = 6.0
        _WaveStrength ("Surface Displacement", Range(0.0, 0.08)) = 0.025
        _FresnelPower ("Fresnel Rim Sharpness", Range(0.5, 6.0)) = 2.4
    }

    SubShader
    {
        Tags
        {
            "RenderType"="Transparent"
            "Queue"="Transparent"
            "RenderPipeline"="UniversalPipeline"
        }

        Pass
        {
            Name "WaterForwardVR"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewDirWS : TEXCOORD1;
                float3 posOS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _DeepColor;
                half4 _ShallowColor;
                half4 _FoamColor;
                float _WaveSpeed;
                float _WaveScale;
                float _WaveStrength;
                float _FresnelPower;
            CBUFFER_END

            float waterWave(float3 p, float t)
            {
                float w1 = sin(p.x * _WaveScale + t * _WaveSpeed) * cos(p.z * _WaveScale - t * _WaveSpeed * 0.8);
                float w2 = sin(p.y * (_WaveScale * 1.3) - t * (_WaveSpeed * 1.2)) * 0.5;
                return (w1 + w2) * 0.5;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float wave = waterWave(IN.positionOS.xyz, _Time.y);
                float3 displacedOS = IN.positionOS.xyz + normalize(IN.normalOS) * (wave * _WaveStrength);

                VertexPositionInputs posInputs = GetVertexPositionInputs(displacedOS);
                OUT.positionHCS = posInputs.positionCS;
                OUT.normalWS = TransformObjectToWorldNormal(SafeNormalize(IN.normalOS));
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                OUT.posOS = displacedOS;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float t = _Time.y;
                float ripple = waterWave(IN.posOS * 1.4, t);

                float3 normalWS = SafeNormalize(IN.normalWS + float3(ripple * 0.18, ripple * 0.12, -ripple * 0.18));
                float3 viewDirWS = SafeNormalize(IN.viewDirWS);

                // Fresnel rim for glossy liquid edge
                float fresnel = pow(1.0 - saturate(dot(normalWS, viewDirWS)), _FresnelPower);

                // Main directional light + glossy specular highlight
                Light mainLight = GetMainLight();
                float3 lightDir = SafeNormalize(mainLight.direction);
                float ndotl = saturate(dot(normalWS, lightDir) * 0.5 + 0.5);

                float3 halfVec = SafeNormalize(lightDir + viewDirWS);
                float spec = pow(max(0.0001, saturate(dot(normalWS, halfVec))), 48.0);

                half3 baseCol = lerp(_DeepColor.rgb, _ShallowColor.rgb, saturate(fresnel + ripple * 0.25));
                half3 litCol = baseCol * (mainLight.color * ndotl + 0.35) + _FoamColor.rgb * (spec * 0.9 + fresnel * 0.35);

                half alpha = lerp(_DeepColor.a, _ShallowColor.a, fresnel);
                return half4(litCol, alpha);
            }
            ENDHLSL
        }
    }
}
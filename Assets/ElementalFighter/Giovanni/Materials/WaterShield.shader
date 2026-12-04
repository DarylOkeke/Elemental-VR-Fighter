Shader "Gio/WaterShield"
{
    Properties
    {
        _CenterColor ("Center Water Color", Color) = (0.08, 0.48, 0.85, 0.14)
        _BorderColor ("Border Ripple Color", Color) = (0.42, 0.84, 1.0, 0.70)
        _IceColor ("Frozen Ice Color", Color) = (0.86, 0.96, 1.0, 0.68)
        _IceBorderColor ("Frozen Ice Border", Color) = (0.96, 0.99, 1.0, 0.92)
        _FrostEdgeColor ("Freeze Sweep Edge", Color) = (1.0, 1.0, 1.0, 1.0)
        _FresnelPower ("Rim Softness", Range(1.0, 6.0)) = 2.4
        _RippleSpeed ("Ripple Speed", Range(0.0, 12.0)) = 4.5
        _RippleFreq ("Ripple Frequency", Range(2.0, 20.0)) = 8.0
        _BlobWobble ("Blob Ripple Strength", Range(0.0, 0.08)) = 0.032
        _FreezeProgress ("Freeze Progress", Range(0.0, 1.0)) = 0.0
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
            Name "WaterShieldBlobVR"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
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
                float3 posOS : TEXCOORD0;
                float3 posWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _CenterColor;
                half4 _BorderColor;
                half4 _IceColor;
                half4 _IceBorderColor;
                half4 _FrostEdgeColor;
                float _FresnelPower;
                float _RippleSpeed;
                float _RippleFreq;
                float _BlobWobble;
                float _FreezeProgress;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                // Normalized vertical height on Unity's default sphere (-0.5 to +0.5 -> 0 to 1)
                float normY = saturate(IN.positionOS.y + 0.5);
                float localFrozen = step(normY, _FreezeProgress);

                // Organic liquid blob ripples that stop moving as the frost wave passes
                float t = _Time.y * _RippleSpeed;
                float wave = sin(IN.positionOS.y * _RippleFreq + t)
                           * cos(IN.positionOS.x * (_RippleFreq * 0.85) - t * 0.9)
                           + sin(IN.positionOS.z * (_RippleFreq * 1.1) + t * 1.2) * 0.5;

                float wobbleAmount = _BlobWobble * (1.0 - localFrozen * 0.85);
                float3 displacedOS = IN.positionOS.xyz + IN.normalOS * (wave * wobbleAmount);

                OUT.posOS = displacedOS;
                OUT.posWS = TransformObjectToWorld(displacedOS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionHCS = TransformWorldToHClip(OUT.posWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.posWS));
                float3 normalWS = normalize(IN.normalWS);

                // View-angle Fresnel rim creates a glowing, rippling border around the blob
                float ndotv = abs(dot(normalWS, viewDirWS));
                float fresnel = pow(saturate(1.0 - ndotv), _FresnelPower);

                float t = _Time.y * _RippleSpeed;
                float normY = saturate(IN.posOS.y + 0.5);

                // Jagged frost line noise so the freeze sweep looks crystalline
                float frostNoise = sin(IN.posOS.x * 18.0) * cos(IN.posOS.y * 14.0) * 0.04;
                float freezeLine = (_FreezeProgress * 1.16) - 0.08;
                float frozenMask = 1.0 - smoothstep(freezeLine - 0.04, freezeLine + 0.04, normY + frostNoise);

                // Bright white-blue flash right along the moving freeze frontier
                float edgeBand = (1.0 - abs(normY + frostNoise - freezeLine) / 0.06);
                float frostFrontier = saturate(edgeBand) * step(0.01, _FreezeProgress) * step(_FreezeProgress, 0.99);

                // Subtle internal water shimmer
                float rippleShimmer = sin(IN.posOS.y * _RippleFreq * 1.3 + t) * cos(IN.posOS.x * _RippleFreq - t * 0.8);
                rippleShimmer = rippleShimmer * 0.5 + 0.5;

                half4 waterCol = lerp(_CenterColor, _BorderColor, saturate(fresnel + rippleShimmer * 0.12));
                half4 iceCol = lerp(_IceColor, _IceBorderColor, fresnel);

                half4 finalCol = lerp(waterCol, iceCol, frozenMask);
                finalCol = lerp(finalCol, _FrostEdgeColor, frostFrontier * 0.75);

                return finalCol;
            }
            ENDHLSL
        }
    }
}
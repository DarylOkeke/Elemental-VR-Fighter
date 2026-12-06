Shader "Gio/AirShield"
{
    Properties
    {
        _AirCenterColor ("Air Center Color", Color) = (0.82, 0.94, 1.0, 0.08)
        _AirBorderColor ("Air Swirl Rim", Color) = (0.90, 0.97, 1.0, 0.55)
        _CloudCoreColor ("Cloud Core Color", Color) = (0.94, 0.96, 0.99, 0.78)
        _CloudShadowColor ("Cloud Soft Underside", Color) = (0.76, 0.83, 0.90, 0.82)
        _CloudRimColor ("Cloud Fluffy Edge", Color) = (1.0, 1.0, 1.0, 0.92)
        _FresnelPower ("Rim Softness", Range(1.0, 6.0)) = 2.2
        _SwirlSpeed ("Air Swirl Speed", Range(0.0, 12.0)) = 5.5
        _AirRippleStrength ("Air Ripple Strength", Range(0.0, 0.08)) = 0.024
        _CloudPuffStrength ("Cloud Puffiness", Range(0.0, 0.14)) = 0.075
        _CloudProgress ("Cloud Harden Progress", Range(0.0, 1.0)) = 0.0
        _FadeAlpha ("Global Fade Alpha", Range(0.0, 1.0)) = 1.0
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
            Name "AirShieldBlobVR"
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
                half4 _AirCenterColor;
                half4 _AirBorderColor;
                half4 _CloudCoreColor;
                half4 _CloudShadowColor;
                half4 _CloudRimColor;
                float _FresnelPower;
                float _SwirlSpeed;
                float _AirRippleStrength;
                float _CloudPuffStrength;
                float _CloudProgress;
                float _FadeAlpha;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float normY = saturate(IN.positionOS.y + 0.5);
                float cloudMask = smoothstep(normY - 0.12, normY + 0.05, _CloudProgress * 1.15);

                // Fast swirling wind displacement when air
                float tAir = _Time.y * _SwirlSpeed;
                float airWave = sin(IN.positionOS.y * 10.0 + IN.positionOS.x * 6.0 - tAir)
                              * cos(IN.positionOS.x * 8.0 + tAir * 0.7);

                // Soft, slow billowing cloud puffs when hardened
                float tCloud = _Time.y * 0.85;
                float puffA = sin(IN.positionOS.x * 7.0 + tCloud) * cos(IN.positionOS.y * 6.0 - tCloud * 0.6);
                float puffB = sin(IN.positionOS.z * 9.0 + IN.positionOS.y * 8.0 + tCloud * 0.5) * 0.5;
                float cloudPuff = (puffA + puffB) * 0.5 + 0.35;

                float disp = lerp(airWave * _AirRippleStrength, cloudPuff * _CloudPuffStrength, cloudMask);
                float3 displacedOS = IN.positionOS.xyz + IN.normalOS * disp;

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

                float ndotv = abs(dot(normalWS, viewDirWS));
                float fresnel = pow(saturate(1.0 - ndotv), _FresnelPower);

                float normY = saturate(IN.posOS.y + 0.5);
                float tAir = _Time.y * _SwirlSpeed;

                // Soft billowing sweep frontier from bottom to top
                float cloudNoise = sin(IN.posOS.x * 11.0 + _Time.y) * cos(IN.posOS.y * 9.0) * 0.06;
                float sweepLine = (_CloudProgress * 1.2) - 0.1;
                float cloudMask = 1.0 - smoothstep(sweepLine - 0.09, sweepLine + 0.09, normY + cloudNoise);

                // Translucent swirling wind streaks
                float streak = sin(IN.posOS.y * 14.0 + IN.posOS.x * 9.0 - tAir * 1.2);
                streak = smoothstep(0.35, 0.95, streak * 0.5 + 0.5);
                half4 airCol = lerp(_AirCenterColor, _AirBorderColor, saturate(fresnel + streak * 0.25));

                // Soft sky-lit cloud shading (brighter on top, gentle blue-gray underneath)
                float topLight = saturate(normalWS.y * 0.5 + 0.5);
                half4 cloudBody = lerp(_CloudShadowColor, _CloudCoreColor, topLight);
                half4 cloudCol = lerp(cloudBody, _CloudRimColor, fresnel * 0.75);

                half4 finalCol = lerp(airCol, cloudCol, cloudMask);
                finalCol.a *= _FadeAlpha;
                return finalCol;
            }
            ENDHLSL
        }
    }
}
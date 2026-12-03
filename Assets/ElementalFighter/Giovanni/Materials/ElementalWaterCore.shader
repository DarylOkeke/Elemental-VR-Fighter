Shader "Gio/ElementalWaterCore"
{
    Properties
    {
        _DeepColor ("Deep Water Tint", Color) = (0.02, 0.28, 0.58, 1)
        _ShallowColor ("Shallow Water Tint", Color) = (0.12, 0.65, 0.92, 1)
        _SkyColor ("Reflected Sky Color", Color) = (0.78, 0.93, 1.0, 1)
        _HorizonColor ("Reflected Horizon Color", Color) = (0.95, 0.98, 1.0, 1)
        [HDR] _SpecularColor ("Sun Specular", Color) = (2.8, 3.0, 3.2, 1)
        _CenterOpacity ("Center Transparency", Range(0.05, 0.6)) = 0.22
        _EdgeOpacity ("Edge Opacity", Range(0.3, 1.0)) = 0.85
        _FresnelPower ("Fresnel Sharpness", Range(1.0, 6.0)) = 3.2
        _Glossiness ("Surface Glossiness", Range(32.0, 256.0)) = 180.0
        _RippleSpeed ("Ripple Speed", Range(0.0, 15.0)) = 6.0
        _RippleStrength ("Ripple Depth", Range(0.0, 0.35)) = 0.14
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
            Name "RealisticWaterForward"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewDirWS : TEXCOORD1;
                float3 posOS : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _DeepColor;
                half4 _ShallowColor;
                half4 _SkyColor;
                half4 _HorizonColor;
                half4 _SpecularColor;
                half _CenterOpacity;
                half _EdgeOpacity;
                half _FresnelPower;
                half _Glossiness;
                half _RippleSpeed;
                half _RippleStrength;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;

                // Subtle organic liquid pulse so the orb feels alive without looking spiky
                float3 nOS = SafeNormalize(IN.normalOS);
                float pulse = sin(IN.positionOS.y * 5.0 + _Time.y * _RippleSpeed)
                            * cos(IN.positionOS.z * 5.0 - _Time.y * (_RippleSpeed * 0.85));
                float3 displacedOS = IN.positionOS.xyz + nOS * (pulse * 0.018);

                VertexPositionInputs posInputs = GetVertexPositionInputs(displacedOS);
                OUT.positionHCS = posInputs.positionCS;
                OUT.normalWS = TransformObjectToWorldNormal(nOS);
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                OUT.posOS = displacedOS;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 normalWS = SafeNormalize(IN.normalWS);
                float3 viewDirWS = SafeNormalize(IN.viewDirWS);

                // Smooth multi-wave normal perturbation for realistic liquid surface
                float t = _Time.y * _RippleSpeed;
                float rX = sin(IN.posOS.z * 11.0 - t) * cos(IN.posOS.y * 9.0 + t * 0.7);
                float rY = cos(IN.posOS.x * 10.0 + t * 0.8) * sin(IN.posOS.z * 8.0 - t * 1.1);
                float rZ = sin(IN.posOS.x * 9.0 - IN.posOS.y * 10.0 + t * 0.9);
                float3 rippledNormal = SafeNormalize(normalWS + float3(rX, rY, rZ) * _RippleStrength);

                Light mainLight = GetMainLight();
                float3 lightDir = SafeNormalize(mainLight.direction);

                // Fresnel: clear in the middle, reflective at the edges
                float ndotv = saturate(dot(rippledNormal, viewDirWS));
                float fresnel = pow(max(0.0001, 1.0 - ndotv), _FresnelPower);

                // Procedural environment reflection (sky above, horizon in middle, deep water below)
                float3 reflDir = reflect(-viewDirWS, rippledNormal);
                float skyFactor = saturate(reflDir.y * 0.5 + 0.5);
                half3 envRefl = lerp(_DeepColor.rgb, _HorizonColor.rgb, smoothstep(0.2, 0.55, skyFactor));
                envRefl = lerp(envRefl, _SkyColor.rgb, smoothstep(0.55, 0.9, skyFactor));

                // Base water volume tint
                float lightWrap = saturate(dot(rippledNormal, lightDir) * 0.45 + 0.55);
                half3 waterBody = lerp(_DeepColor.rgb, _ShallowColor.rgb, lightWrap);

                // Combine clear water body with glossy Fresnel reflection
                half3 color = lerp(waterBody, envRefl, saturate(fresnel * 0.9 + 0.12));

                // Sharp wet specular highlight
                float3 halfVec = SafeNormalize(lightDir + viewDirWS);
                float spec = pow(max(0.0001, saturate(dot(rippledNormal, halfVec))), _Glossiness);
                color += _SpecularColor.rgb * spec;

                half alpha = lerp(_CenterOpacity, _EdgeOpacity, fresnel);
                alpha = saturate(alpha + spec * 0.85);

                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
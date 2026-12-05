Shader "Gio/ElementalFireCore"
{
    Properties
    {
        [HDR] _CoreColor ("Core Glow Color", Color) = (2.5, 2.2, 1.0, 1)
        [HDR] _MidColor ("Mid Flame Color", Color) = (1.8, 0.55, 0.05, 1)
        _OuterColor ("Outer Edge Color", Color) = (0.9, 0.1, 0.0, 1)
        _CoreSize ("Core Size", Range(0.1, 5.0)) = 2.2
        _EdgeFalloff ("Edge Transparency Falloff", Range(0.5, 6.0)) = 2.5
        _FlickerSpeed ("Flicker Speed", Range(0.0, 20.0)) = 8.0
        _FlickerAmount ("Flicker Amount", Range(0.0, 0.3)) = 0.08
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
            Name "FireCoreForward"
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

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
                half4 _CoreColor;
                half4 _MidColor;
                half4 _OuterColor;
                half _CoreSize;
                half _EdgeFalloff;
                half _FlickerSpeed;
                half _FlickerAmount;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                OUT.posOS = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 normalWS = normalize(IN.normalWS);
                float3 viewDirWS = normalize(IN.viewDirWS);

                // 1.0 at the center facing the camera, 0.0 at the outer silhouette edge
                float ndotv = saturate(dot(normalWS, viewDirWS));

                // Subtle animated flame flicker
                float wave = sin(IN.posOS.z * 8.0 - _Time.y * _FlickerSpeed)
                           * cos(IN.posOS.y * 6.0 + _Time.y * (_FlickerSpeed * 0.7));
                float centerMask = saturate(ndotv + wave * _FlickerAmount);

                // Blend Outer -> Mid -> Hot Core
                half3 flameColor = lerp(_OuterColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.55, centerMask));
                half coreMask = pow(centerMask, _CoreSize);
                flameColor = lerp(flameColor, _CoreColor.rgb, coreMask);

                // Smooth fade to 0 alpha at the outer edges
                half alpha = pow(centerMask, _EdgeFalloff);

                return half4(flameColor, alpha);
            }
            ENDHLSL
        }
    }
}
Shader "Gio/ElementalAirCore"
{
    Properties
    {
        [HDR] _CoreColor ("Core Wind Color", Color) = (1.35, 1.5, 1.55, 1)
        _MidColor ("Mid Wind Color", Color) = (0.72, 0.95, 0.96, 1)
        _OuterColor ("Outer Mist Color", Color) = (0.45, 0.85, 0.9, 1)
        _MaxOpacity ("Max Opacity", Range(0.1, 1.0)) = 0.72
        _EdgeFalloff ("Edge Transparency Falloff", Range(0.5, 6.0)) = 2.4
        _SwirlSpeed ("Swirl Speed", Range(0.0, 25.0)) = 12.0
        _SwirlDensity ("Swirl Streaks", Range(1.0, 12.0)) = 5.0
        _SwirlStrength ("Swirl Visibility", Range(0.0, 0.8)) = 0.35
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
            Name "AirCoreForward"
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
                half _MaxOpacity;
                half _EdgeFalloff;
                half _SwirlSpeed;
                half _SwirlDensity;
                half _SwirlStrength;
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

                // Spiraling wind streaks wrapping around the projectile's Z axis
                float angle = atan2(IN.posOS.y, IN.posOS.x);
                float spiral = sin(angle * _SwirlDensity + IN.posOS.z * 7.0 - _Time.y * _SwirlSpeed);
                float streaks = spiral * 0.5 + 0.5;

                // Blend Outer -> Mid -> Bright Wind Core
                half3 windColor = lerp(_OuterColor.rgb, _MidColor.rgb, smoothstep(0.0, 0.6, ndotv));
                windColor = lerp(windColor, _CoreColor.rgb, pow(ndotv, 2.2) * lerp(0.75, 1.0, streaks));

                // Softly fade to 0 alpha at the outer edges, modulated by the wind streaks
                float streakAlpha = lerp(1.0 - _SwirlStrength, 1.0, streaks);
                half alpha = pow(ndotv, _EdgeFalloff) * streakAlpha * _MaxOpacity;

                return half4(windColor, alpha);
            }
            ENDHLSL
        }
    }
}
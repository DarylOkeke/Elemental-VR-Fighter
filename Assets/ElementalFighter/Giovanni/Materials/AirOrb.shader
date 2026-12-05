Shader "Gio/AirOrb"
{
    Properties
    {
        _MistColor ("Subtle Core Mist", Color) = (0.85, 0.94, 1.0, 0.04)
        _StreakColor ("Wind Streak Color", Color) = (0.95, 0.99, 1.0, 0.72)
        _SwirlSpeed ("Swirl Speed", Range(0.0, 20.0)) = 9.0
        _StreakDensity ("Streak Density", Range(2.0, 14.0)) = 6.0
        _WobbleStrength ("Turbulence Strength", Range(0.0, 0.08)) = 0.025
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
            Name "AirOrbWindVR"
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
                half4 _MistColor;
                half4 _StreakColor;
                float _SwirlSpeed;
                float _StreakDensity;
                float _WobbleStrength;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float t = _Time.y * _SwirlSpeed;
                float gust = sin(IN.positionOS.y * 12.0 + t) * cos(IN.positionOS.x * 9.0 - t * 0.7);
                float3 displacedOS = IN.positionOS.xyz + IN.normalOS * (gust * _WobbleStrength);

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

                // Softly fade the very outer silhouette so it never looks like a hard bubble edge
                float ndotv = abs(dot(normalWS, viewDirWS));
                float softEdge = smoothstep(0.05, 0.45, ndotv);

                float angle = atan2(IN.posOS.z, IN.posOS.x);
                float t = _Time.y * _SwirlSpeed;

                // Two counter-rotating wispy wind currents broken up by turbulence
                float bandA = sin(angle * 2.0 + IN.posOS.y * _StreakDensity * 3.14159 - t);
                float breakA = sin(angle * 3.0 - IN.posOS.y * 8.0 + t * 0.65);
                float streakA = smoothstep(0.45, 0.92, bandA * 0.5 + 0.5) * smoothstep(0.1, 0.85, breakA * 0.5 + 0.5);

                float bandB = sin(angle * 3.0 - IN.posOS.y * (_StreakDensity * 0.8) * 3.14159 + t * 1.15);
                float breakB = cos(angle * 2.0 + IN.posOS.y * 10.0 - t * 0.5);
                float streakB = smoothstep(0.55, 0.95, bandB * 0.5 + 0.5) * smoothstep(0.15, 0.85, breakB * 0.5 + 0.5);

                float windMask = saturate(streakA + streakB * 0.75) * softEdge;

                half4 col = lerp(_MistColor, _StreakColor, windMask);
                col.a = lerp(_MistColor.a * softEdge, _StreakColor.a, windMask);
                return col;
            }
            ENDHLSL
        }
    }
}
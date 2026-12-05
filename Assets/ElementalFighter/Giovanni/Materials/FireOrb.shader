Shader "Gio/FireOrb"
{
    Properties
    {
        _CoreColor ("White-Hot Core", Color) = (1.0, 0.98, 0.84, 1.0)
        _InnerColor ("Blazing Yellow-Orange", Color) = (1.0, 0.62, 0.08, 1.0)
        _OuterColor ("Deep Crimson-Orange", Color) = (0.88, 0.14, 0.01, 0.96)
        _FlameSpeed ("Turbulence Speed", Range(0.5, 14.0)) = 5.2
        _NoiseScale ("Flame Detail Scale", Range(1.0, 12.0)) = 5.0
        _WobbleStrength ("Flame Displacement", Range(0.0, 0.14)) = 0.065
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
            Name "FireOrbVR"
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
                half4 _CoreColor;
                half4 _InnerColor;
                half4 _OuterColor;
                float _FlameSpeed;
                float _NoiseScale;
                float _WobbleStrength;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);

                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            float Fbm(float2 p)
            {
                float total = 0.0;
                float amp = 0.5;
                for (int i = 0; i < 4; i++)
                {
                    total += amp * ValueNoise(p);
                    p = p * 2.04 + float2(13.7, 29.3);
                    amp *= 0.5;
                }
                return total;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float t = _Time.y * _FlameSpeed;
                float2 sampleUV = float2(IN.positionOS.x + IN.positionOS.z, IN.positionOS.y) * _NoiseScale;
                float n = ValueNoise(sampleUV - float2(0.0, t)) - 0.5;

                float topFactor = saturate(IN.positionOS.y + 0.6);
                float3 displacedOS = IN.positionOS.xyz + IN.normalOS * (n * _WobbleStrength * (0.4 + topFactor));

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

                float t = _Time.y * _FlameSpeed;
                float angle = atan2(IN.posOS.z, IN.posOS.x) / 3.14159;
                float2 uv = float2(angle * 2.2, IN.posOS.y * 2.4) * _NoiseScale;

                float warp = Fbm(uv - float2(0.0, t * 0.85));
                float flame = Fbm(uv + float2(warp * 1.5, -t * 1.45));

                float heat = saturate(ndotv * 1.05 + (flame - 0.34) * 0.85);

                half4 col = lerp(_OuterColor, _InnerColor, smoothstep(0.15, 0.52, heat));
                col = lerp(col, _CoreColor, smoothstep(0.58, 0.88, heat));

                float edgeAlpha = smoothstep(0.05, 0.38, ndotv + (flame - 0.48) * 0.48);
                col.rgb *= 1.55;
                col.a *= edgeAlpha;
                return col;
            }
            ENDHLSL
        }
    }
}
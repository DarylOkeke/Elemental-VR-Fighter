Shader "Gio/EarthHole"
{
    Properties
    {
        _PitDeepColor ("Deep Pit Shadow", Color) = (0.02, 0.015, 0.01, 0.98)
        _PitWallColor ("Inner Earth Wall", Color) = (0.16, 0.12, 0.08, 0.96)
        _RimDirtColor ("Broken Dirt Rim", Color) = (0.36, 0.28, 0.20, 0.92)
        _CrackColor ("Ground Crack Color", Color) = (0.05, 0.04, 0.03, 0.92)
        _FadeAlpha ("Fade Alpha", Range(0.0, 1.0)) = 1.0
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
            Name "EarthHoleVR"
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
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _PitDeepColor;
                half4 _PitWallColor;
                half4 _RimDirtColor;
                half4 _CrackColor;
                float _FadeAlpha;
            CBUFFER_END

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.23);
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

            float Fbm3(float2 p)
            {
                float total = 0.0;
                float amp = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    total += amp * ValueNoise(p);
                    p = p * 2.04 + float2(13.7, 29.1);
                    amp *= 0.5;
                }
                return total;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 centered = (IN.uv - float2(0.5, 0.5)) * 2.0;
                float radius = length(centered);
                float angle = atan2(centered.y, centered.x);

                float grain = Fbm3(IN.uv * 11.0);
                float fineSoil = ValueNoise(IN.uv * 28.0);
                float dist = radius + (grain - 0.5) * 0.22;

                // Sunken depth gradient inside the pit
                float deepMask = 1.0 - smoothstep(0.14, 0.42, dist);
                float pitEdgeMask = 1.0 - smoothstep(0.42, 0.54, dist);

                // Directional rim lighting to fake 3D raised dirt edges
                float2 dir2D = centered / max(radius, 0.001);
                float rimLight = dot(dir2D, normalize(float2(0.55, 0.83))) * 0.5 + 0.5;
                float soilShade = 0.72 + (fineSoil * 0.42) + (rimLight * 0.22);

                half3 pitColor = lerp(_PitWallColor.rgb * (0.75 + grain * 0.35), _PitDeepColor.rgb, deepMask);
                half3 rimColor = _RimDirtColor.rgb * soilShade;
                half3 baseRGB = lerp(rimColor, pitColor, pitEdgeMask);

                // Radial fracture cracks spreading out from the broken edge
                float crackWaveA = abs(sin(angle * 5.0 + grain * 2.8));
                float crackWaveB = abs(cos(angle * 8.0 - grain * 3.4));
                float crackLines = (1.0 - smoothstep(0.0, 0.075, crackWaveA))
                                 + (1.0 - smoothstep(0.0, 0.055, crackWaveB)) * 0.75;
                float crackRange = smoothstep(0.38, 0.52, dist) * (1.0 - smoothstep(0.72, 0.96, dist));
                float crackMask = saturate(crackLines) * crackRange;

                baseRGB = lerp(baseRGB, _CrackColor.rgb, crackMask * 0.85);

                float rimAlpha = 1.0 - smoothstep(0.58, 0.82, dist);
                float finalAlpha = saturate(max(rimAlpha, crackMask * 0.85)) * _FadeAlpha;

                return half4(baseRGB, finalAlpha);
            }
            ENDHLSL
        }
    }
}
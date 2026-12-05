Shader "Gio/FireWall"
{
    Properties
    {
        _CoreColor ("Base White-Hot Flame", Color) = (1.0, 0.96, 0.72, 1.0)
        _MidColor ("Bright Orange Flame", Color) = (1.0, 0.46, 0.04, 0.96)
        _TipColor ("Deep Crimson Tip", Color) = (0.78, 0.08, 0.01, 0.88)
        _FlameSpeed ("Flame Rise Speed", Range(1.0, 14.0)) = 5.8
        _NoiseScale ("Flame Detail Scale", Range(2.0, 14.0)) = 5.4
        _WaveStrength ("Curtain Ripple Strength", Range(0.0, 0.16)) = 0.08
        _BurnFade ("Dissolve Alpha", Range(0.0, 1.0)) = 1.0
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
            Name "FireWallVR"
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
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 posOS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _MidColor;
                half4 _TipColor;
                float _FlameSpeed;
                float _NoiseScale;
                float _WaveStrength;
                float _BurnFade;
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

            float Fbm(float2 p)
            {
                float total = 0.0;
                float amp = 0.5;
                for (int i = 0; i < 4; i++)
                {
                    total += amp * ValueNoise(p);
                    p = p * 2.02 + float2(19.3, 41.7);
                    amp *= 0.5;
                }
                return total;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float t = _Time.y * _FlameSpeed;
                float layerPhase = IN.positionOS.z * 4.0;
                float n = ValueNoise(float2(IN.uv.x * 5.5 + layerPhase, IN.uv.y * 4.5 - t * 0.9)) - 0.5;

                float3 displacedOS = IN.positionOS.xyz + IN.normalOS * (n * _WaveStrength * (0.25 + IN.uv.y));

                OUT.positionHCS = TransformObjectToHClip(displacedOS);
                OUT.uv = IN.uv;
                OUT.posOS = displacedOS;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float v = saturate(IN.uv.y);
                float t = _Time.y * _FlameSpeed;
                float layerOffset = IN.posOS.z * 3.1;

                float2 baseUV = float2(IN.uv.x * _NoiseScale + layerOffset, v * (_NoiseScale * 0.78));
                float2 warp = float2(
                    Fbm(baseUV + float2(0.0, -t * 0.65)),
                    Fbm(baseUV + float2(5.2, -t * 0.95))
                );

                float flameNoise = Fbm(baseUV + (warp - 0.5) * 2.1 + float2(0.0, -t * 1.15));
                float detailLick = Fbm(baseUV * 2.2 + float2(warp.x, -t * 1.7));
                float combined = saturate(flameNoise * 0.68 + detailLick * 0.45);

                float topTaper = smoothstep(0.20, 1.0, v);
                float halfWidth = lerp(0.45, 0.16, topTaper);

                float distX = abs(IN.uv.x - 0.5);
                float noisyEdge = distX + (0.5 - combined) * 0.13;
                float sideMask = 1.0 - smoothstep(halfWidth - 0.12, halfWidth, noisyEdge);
                float sideSafeFade = 1.0 - smoothstep(0.42, 0.495, distX);

                float normX = saturate(distX / max(halfWidth, 0.05));
                float bottomCurve = normX * normX * 0.07;
                float bottomMask = smoothstep(bottomCurve, bottomCurve + 0.06, v);

                float tongueCutoff = 0.52 + combined * 0.44;
                float topTongueMask = 1.0 - smoothstep(tongueCutoff - 0.18, tongueCutoff, v);
                float topSafeFade = 1.0 - smoothstep(0.75, 0.985, v);

                float alphaMask = sideMask * sideSafeFade * bottomMask * topTongueMask * topSafeFade;

                float baseHeat = (1.0 - smoothstep(0.0, 0.30, v)) * 0.38;
                float heat = saturate((1.0 - v * 0.92) + (combined - 0.42) * 0.55 + baseHeat);

                half4 col = lerp(_TipColor, _MidColor, smoothstep(0.16, 0.52, heat));
                col = lerp(col, _CoreColor, smoothstep(0.62, 0.92, heat));

                col.rgb *= 1.45;
                col.a *= alphaMask * _BurnFade;
                return col;
            }
            ENDHLSL
        }
    }
}
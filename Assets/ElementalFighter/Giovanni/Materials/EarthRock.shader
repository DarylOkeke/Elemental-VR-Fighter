Shader "Gio/EarthRock"
{
    Properties
    {
        _HardenProgress ("Harden Progress", Range(0.0, 1.0)) = 0.0
        _BaseRockColor ("Dusty Earth Color", Color) = (0.46, 0.37, 0.28, 1.0)
        _DarkRockColor ("Crevice Dirt Color", Color) = (0.24, 0.19, 0.14, 1.0)
        _HardRockColor ("Hardened Slate Color", Color) = (0.28, 0.30, 0.33, 1.0)
        _HardEdgeColor ("Hardened Flash Color", Color) = (0.85, 0.88, 0.92, 1.0)
        _NoiseScale ("Rock Grain Scale", Range(2.0, 20.0)) = 7.5
    }

    SubShader
    {
        Tags
        {
            "RenderType"="Opaque"
            "Queue"="Geometry"
            "RenderPipeline"="UniversalPipeline"
        }

        Pass
        {
            Name "EarthRockVR"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            ZWrite On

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
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                float _HardenProgress;
                half4 _BaseRockColor;
                half4 _DarkRockColor;
                half4 _HardRockColor;
                half4 _HardEdgeColor;
                float _NoiseScale;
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

            float RockGrain(float3 p)
            {
                float n1 = ValueNoise(p.xy * _NoiseScale);
                float n2 = ValueNoise(p.yz * (_NoiseScale * 1.6) + float2(5.2, 1.3));
                float n3 = ValueNoise(p.xz * (_NoiseScale * 2.3) + float2(2.7, 9.1));
                return saturate(n1 * 0.5 + n2 * 0.3 + n3 * 0.2);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                OUT.posOS = IN.positionOS.xyz;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float grain = RockGrain(IN.posOS);
                float normY = saturate(IN.posOS.y + 0.5);

                float sweepLine = (_HardenProgress * 1.24) - 0.12;
                float hardenMask = 1.0 - smoothstep(sweepLine - 0.06, sweepLine + 0.06, normY + (grain - 0.5) * 0.08);
                float flashBand = saturate(1.0 - abs(normY - sweepLine) / 0.08)
                                * step(0.01, _HardenProgress)
                                * step(_HardenProgress, 0.99);

                half3 softRock = lerp(_DarkRockColor.rgb, _BaseRockColor.rgb, smoothstep(0.22, 0.78, grain));
                half3 hardRock = lerp(_DarkRockColor.rgb * 0.65, _HardRockColor.rgb, smoothstep(0.18, 0.82, grain));
                half3 albedo = lerp(softRock, hardRock, hardenMask);

                float3 nWS = normalize(IN.normalWS);
                float3 lightDir = normalize(float3(0.45, 0.85, 0.35));
                float ndotl = saturate(dot(nWS, lightDir));
                float lighting = 0.38 + (ndotl * 0.62);

                half3 litColor = albedo * lighting;
                litColor = lerp(litColor, _HardEdgeColor.rgb, flashBand * 0.75);

                return half4(litColor, 1.0);
            }
            ENDHLSL
        }
    }
}
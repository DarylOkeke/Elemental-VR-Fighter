Shader "Gio/EarthUltimateRock"
{
    Properties
    {
        _DarkDirtColor ("Dark Soil Patch", Color) = (0.17, 0.12, 0.08, 1.0)
        _MidDirtColor ("Main Dirt Brown", Color) = (0.31, 0.22, 0.14, 1.0)
        _LightDirtColor ("Dry Dusty Patch", Color) = (0.43, 0.33, 0.22, 1.0)
        _Hardness ("Dirt To Packed Earth", Range(0, 1)) = 0.0
        _HardenFlash ("Harden Pulse", Range(0, 1)) = 0.0
        _PatchScale ("Patch Size Scale", Float) = 0.42
        _GrainScale ("Dirt Grit Scale", Float) = 6.5
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "EarthUltimateRockVR"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 posWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _DarkDirtColor;
                half4 _MidDirtColor;
                half4 _LightDirtColor;
                float _Hardness;
                float _HardenFlash;
                float _PatchScale;
                float _GrainScale;
            CBUFFER_END

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float Noise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                float3 u = f * f * (3.0 - 2.0 * f);

                float n000 = Hash31(i + float3(0, 0, 0));
                float n100 = Hash31(i + float3(1, 0, 0));
                float n010 = Hash31(i + float3(0, 1, 0));
                float n110 = Hash31(i + float3(1, 1, 0));
                float n001 = Hash31(i + float3(0, 0, 1));
                float n101 = Hash31(i + float3(1, 0, 1));
                float n011 = Hash31(i + float3(0, 1, 1));
                float n111 = Hash31(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, u.x);
                float nx10 = lerp(n010, n110, u.x);
                float nx01 = lerp(n001, n101, u.x);
                float nx11 = lerp(n011, n111, u.x);

                float nxy0 = lerp(nx00, nx10, u.y);
                float nxy1 = lerp(nx01, nx11, u.y);

                return lerp(nxy0, nxy1, u.z);
            }

            float PatchFbm(float3 p)
            {
                float total = 0.0;
                float amp = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    total += amp * Noise3D(p);
                    p = p * 2.07 + float3(11.3, 17.9, 23.1);
                    amp *= 0.5;
                }
                return total;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                OUT.posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionHCS = TransformWorldToHClip(OUT.posWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 wp = IN.posWS;

                // Broad irregular blotches of dark soil, medium brown, and dry dusty earth (no stripes/waves)
                float broadPatch = PatchFbm(wp * _PatchScale);
                float midPatch = PatchFbm(wp * (_PatchScale * 2.4) + float3(19.4, 7.2, 13.8));
                float fineGrit = Noise3D(wp * _GrainScale);
                float microSpeck = Noise3D(wp * (_GrainScale * 2.7) + float3(4.1, 9.7, 2.3));

                float3 albedo = lerp(_DarkDirtColor.rgb, _MidDirtColor.rgb, smoothstep(0.28, 0.72, broadPatch));
                albedo = lerp(albedo, _LightDirtColor.rgb, smoothstep(0.50, 0.85, midPatch) * 0.65);

                // Natural sandy/earthy surface grit variation
                float gritShade = lerp(0.82, 1.14, fineGrit * 0.65 + microSpeck * 0.35);
                albedo *= gritShade;

                // Slightly drier, firmer dirt tone once hardened
                albedo = lerp(albedo * 0.90, albedo * 1.06, _Hardness);

                // Tactile bumpy dirt normal without any directional lines
                float3 n = normalize(IN.normalWS);
                float3 bump = float3(
                    Noise3D(wp * 4.2 + float3(0.3, 0.0, 0.0)) - 0.5,
                    Noise3D(wp * 4.2 + float3(0.0, 0.3, 0.0)) - 0.5,
                    Noise3D(wp * 4.2 + float3(0.0, 0.0, 0.3)) - 0.5
                );
                n = normalize(n + bump * 0.34);

                Light mainLight = GetMainLight();
                float ndotl = saturate(dot(n, mainLight.direction));
                float3 lighting = (mainLight.color * (ndotl * 0.82 + 0.18)) + SampleSH(n) * 0.52;

                float3 finalCol = albedo * lighting;
                finalCol += float3(0.60, 0.46, 0.30) * (_HardenFlash * 0.30);

                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
}
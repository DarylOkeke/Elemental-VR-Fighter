Shader "Gio/ElementalEarthCore"
{
    Properties
    {
        _BaseRockColor ("Base Stone Color", Color) = (0.36, 0.31, 0.26, 1)
        _DarkRockColor ("Crevice / Strata Color", Color) = (0.14, 0.11, 0.09, 1)
        _HighlightRockColor ("Dust / Mineral Edge Color", Color) = (0.55, 0.49, 0.42, 1)
        _AmbientColor ("Shadow Ambient Tint", Color) = (0.16, 0.17, 0.19, 1)
        _NoiseScale ("Rock Grain Scale", Range(2.0, 20.0)) = 7.5
        _BumpStrength ("Surface Roughness / Bump", Range(0.0, 1.5)) = 0.65
        _CrackContrast ("Crevice Depth", Range(0.5, 4.0)) = 1.8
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
            Name "RealisticEarthForward"
            Tags { "LightMode"="UniversalForward" }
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
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewDirWS : TEXCOORD1;
                float3 posOS : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseRockColor;
                half4 _DarkRockColor;
                half4 _HighlightRockColor;
                half4 _AmbientColor;
                half _NoiseScale;
                half _BumpStrength;
                half _CrackContrast;
            CBUFFER_END

            // 3D hash & value noise for seamless procedural stone
            float hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float noise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = hash31(i + float3(0, 0, 0));
                float n100 = hash31(i + float3(1, 0, 0));
                float n010 = hash31(i + float3(0, 1, 0));
                float n110 = hash31(i + float3(1, 1, 0));
                float n001 = hash31(i + float3(0, 0, 1));
                float n101 = hash31(i + float3(1, 0, 1));
                float n011 = hash31(i + float3(0, 1, 1));
                float n111 = hash31(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);

                float nxy0 = lerp(nx00, nx10, f.y);
                float nxy1 = lerp(nx01, nx11, f.y);

                return lerp(nxy0, nxy1, f.z);
            }

            float rockFBM(float3 p)
            {
                float val = 0.0;
                float amp = 0.5;
                val += noise3D(p) * amp;
                p *= 2.07; amp *= 0.5;
                val += noise3D(p) * amp;
                p *= 2.03; amp *= 0.5;
                val += noise3D(p) * amp;
                return val;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.normalWS = TransformObjectToWorldNormal(SafeNormalize(IN.normalOS));
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(posInputs.positionWS);
                OUT.posOS = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 p = IN.posOS * _NoiseScale;

                // Multi-scale rock grain + strata veins
                float baseNoise = rockFBM(p);
                float fineGrain = noise3D(p * 4.5);
                float strata = sin(IN.posOS.y * 14.0 + baseNoise * 5.0) * 0.5 + 0.5;

                // Procedural surface bump via finite differences
                float eps = 0.06;
                float nx = rockFBM(p + float3(eps, 0, 0)) - baseNoise;
                float ny = rockFBM(p + float3(0, eps, 0)) - baseNoise;
                float nz = rockFBM(p + float3(0, 0, eps)) - baseNoise;
                float3 bumpOffset = float3(nx, ny, nz) * (_BumpStrength * 4.0);

                float3 normalWS = SafeNormalize(IN.normalWS - bumpOffset);
                float3 viewDirWS = SafeNormalize(IN.viewDirWS);

                // Combine stone colors: dark crevices -> base stone -> dusty mineral highlights
                float creviceMask = pow(saturate(baseNoise), _CrackContrast);
                half3 albedo = lerp(_DarkRockColor.rgb, _BaseRockColor.rgb, creviceMask);
                albedo = lerp(albedo, _HighlightRockColor.rgb, saturate(strata * 0.35 + fineGrain * 0.25));

                // Realistic matte stone lighting (Lambertian + subtle dusty rim)
                Light mainLight = GetMainLight();
                float3 lightDir = SafeNormalize(mainLight.direction);
                float ndotl = saturate(dot(normalWS, lightDir));

                // Faint matte mineral sheen (very low gloss so it never looks plastic)
                float3 halfVec = SafeNormalize(lightDir + viewDirWS);
                float roughSpec = pow(max(0.0001, saturate(dot(normalWS, halfVec))), 16.0) * 0.08 * fineGrain;

                // Hemisphere ambient so shadowed facets have natural depth
                float skyAmbient = saturate(normalWS.y * 0.5 + 0.5);
                half3 ambient = _AmbientColor.rgb * lerp(0.55, 1.15, skyAmbient);

                half3 litColor = albedo * (mainLight.color * ndotl + ambient) + roughSpec;

                return half4(litColor, 1.0);
            }
            ENDHLSL
        }
    }
}
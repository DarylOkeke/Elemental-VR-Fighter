Shader "Gio/FireUltFlamethrower"
{
    Properties
    {
        _CoreColor ("White-Hot Flame Core", Color) = (1.0, 0.96, 0.72, 1.0)
        _MidColor ("Blazing Flame Orange", Color) = (1.0, 0.42, 0.04, 1.0)
        _OuterColor ("Crimson Flame Edge", Color) = (0.72, 0.06, 0.01, 0.90)
        _ScrollSpeed ("Flame Jet Speed", Float) = 9.5
        _NoiseScale ("Turbulence Scale", Float) = 4.8
        _Fade ("Beam Visibility", Range(0, 1)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "FireUltFlamethrowerVR"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha One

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
                half4 _CoreColor;
                half4 _MidColor;
                half4 _OuterColor;
                float _ScrollSpeed;
                float _NoiseScale;
                float _Fade;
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
                for (int i = 0; i < 3; i++)
                {
                    total += amp * ValueNoise(p);
                    p = p * 2.05 + float2(11.3, 17.7);
                    amp *= 0.5;
                }
                return total;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                OUT.uv = IN.uv;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                // LineRenderer UV: x = along beam (0 cloud -> 1 ground), y = across width (0 -> 1)
                float across = abs(IN.uv.y - 0.5) * 2.0;
                float along = IN.uv.x;

                float t = _Time.y * _ScrollSpeed;
                float2 flowUV = float2(along * _NoiseScale * 2.6 - t, IN.uv.y * _NoiseScale);
                float warp = Fbm(flowUV);
                float flames = Fbm(flowUV * 1.6 + float2(-t * 0.65, warp * 1.4));

                // Ragged roaring flame silhouette
                float edgeMask = 1.0 - smoothstep(0.18, 0.95, across - (flames - 0.45) * 0.65);
                float endFade = smoothstep(0.0, 0.07, along) * (1.0 - smoothstep(0.92, 1.0, along));

                float heat = saturate((1.0 - across) * 0.85 + (flames - 0.25) * 0.75);
                float3 col = lerp(_OuterColor.rgb, _MidColor.rgb, smoothstep(0.15, 0.55, heat));
                col = lerp(col, _CoreColor.rgb, smoothstep(0.62, 0.90, heat));
                col *= 1.65;

                float alpha = saturate(edgeMask * endFade) * _Fade;
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
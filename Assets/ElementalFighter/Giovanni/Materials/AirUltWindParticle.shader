Shader "Gio/AirUltWindParticle"
{
    Properties
    {
        _BaseColor ("Wind Core Tint", Color) = (0.86, 0.95, 1.0, 0.65)
        _FrostTint ("Frosty Blue Edge Tint", Color) = (0.48, 0.82, 1.0, 0.80)
        _SwirlSpeed ("Wind Swirl Speed", Float) = 2.6
        _NoiseScale ("Wisp Detail Scale", Float) = 3.6
        _UseCenterBand ("Enable Eye-Level Clear Ring", Float) = 0.0
        _BandCenterY ("Clear Ring World Y", Float) = 1.5
        _BandHalfHeight ("Clear Ring Half Height", Float) = 0.52
        _BandMinAlpha ("Center Ring Opacity Multiplier", Range(0.05, 1.0)) = 0.16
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
            Name "AirUltWindParticleVR"
            Tags { "LightMode" = "UniversalForward" }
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
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 posWS : TEXCOORD1;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _FrostTint;
                float _SwirlSpeed;
                float _NoiseScale;
                float _UseCenterBand;
                float _BandCenterY;
                float _BandHalfHeight;
                float _BandMinAlpha;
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

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                OUT.uv = IN.uv;
                OUT.color = IN.color;
                OUT.posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(OUT.posWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 centered = (IN.uv - 0.5) * 2.0;
                float dist = length(centered);
                float radialMask = saturate(1.0 - dist);
                radialMask = radialMask * radialMask * (3.0 - 2.0 * radialMask);

                float t = _Time.y * _SwirlSpeed;
                float2 streakUV = float2(IN.uv.x * _NoiseScale - t * 0.65, IN.uv.y * (_NoiseScale * 1.8));
                float n1 = ValueNoise(streakUV);
                float n2 = ValueNoise(streakUV * 2.1 + float2(-t * 0.9, n1 * 1.2));
                float wisp = saturate(n1 * 0.62 + n2 * 0.38);

                // Keep top and bottom of the sphere dense while clearing the center ring around eye level
                float bandFactor = 1.0;
                if (_UseCenterBand > 0.5)
                {
                    float distFromBand = abs(IN.posWS.y - _BandCenterY);
                    float edgeT = smoothstep(_BandHalfHeight * 0.25, _BandHalfHeight, distFromBand);
                    bandFactor = lerp(_BandMinAlpha, 1.0, edgeT);
                }

                float alpha = radialMask * smoothstep(0.18, 0.85, wisp) * _BaseColor.a * IN.color.a * bandFactor;
                float3 col = lerp(_FrostTint.rgb, _BaseColor.rgb, saturate(radialMask * 0.75 + wisp * 0.35)) * IN.color.rgb;

                clip(alpha - 0.008);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
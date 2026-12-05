Shader "Gio/FirePlume"
{
    Properties
    {
        _CoreColor ("Base Hot Flame", Color) = (1.0, 0.94, 0.62, 1.0)
        _MidColor ("Orange Flame", Color) = (1.0, 0.42, 0.04, 0.95)
        _SmokeColor ("Thick Dark Smoke", Color) = (0.14, 0.12, 0.12, 0.88)
        _FireHeight ("Fire-to-Smoke Transition", Range(0.1, 0.9)) = 0.42
        _ScrollSpeed ("Rise Speed", Range(1.0, 15.0)) = 4.5
        _NoiseScale ("Turbulence Detail", Range(2.0, 12.0)) = 4.6
        _RippleFreq ("Ripple Count", Range(4.0, 24.0)) = 13.0
        _RippleSpeed ("Ripple Rise Speed", Range(1.0, 18.0)) = 8.5
        _RippleAmp ("Ripple Depth", Range(0.0, 0.25)) = 0.095
        _OverallAlpha ("Opacity", Range(0.0, 1.0)) = 0.92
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
            Name "FirePlumeVR"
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
                float3 posWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _MidColor;
                half4 _SmokeColor;
                float _FireHeight;
                float _ScrollSpeed;
                float _NoiseScale;
                float _RippleFreq;
                float _RippleSpeed;
                float _RippleAmp;
                float _OverallAlpha;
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
                    p = p * 2.03 + float2(15.7, 37.2);
                    amp *= 0.5;
                }
                return total;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float v = saturate(IN.uv.y);
                float angle = IN.uv.x * 6.2831853;
                float t = _Time.y * _RippleSpeed;

                // Multiple layered ripples rising up the plume and converging to the center point
                float rippleA = sin(v * _RippleFreq - t + sin(angle * 2.0) * 0.6);
                float rippleB = cos(v * (_RippleFreq * 1.45) - t * 1.25 + angle * 3.0) * 0.55;
                float rippleC = sin(v * (_RippleFreq * 0.7) - t * 0.8 - angle * 2.0) * 0.45;
                float combinedRipple = (rippleA + rippleB + rippleC) * 0.5;

                // Pin bottom slightly and pinch cleanly to zero at the center point tip
                float envelope = sin(v * 3.14159265) * (1.0 - v * 0.35);

                // Subtle organic sway as the smoke rises
                float swayX = sin(v * 4.5 - t * 0.55) * 0.06 * v * (1.0 - v);
                float swayZ = cos(v * 3.8 - t * 0.48) * 0.06 * v * (1.0 - v);

                float3 radialDir = normalize(float3(IN.normalOS.x, 0.0, IN.normalOS.z) + float3(0.0001, 0.0, 0.0));
                float3 displacedOS = IN.positionOS.xyz
                    + radialDir * (combinedRipple * _RippleAmp * envelope)
                    + float3(swayX, 0.0, swayZ);

                OUT.posWS = TransformObjectToWorld(displacedOS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionHCS = TransformWorldToHClip(OUT.posWS);
                OUT.uv = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float v = saturate(IN.uv.y);
                float t = _Time.y * _ScrollSpeed;

                // Seamless cylindrical UV sampling for FBM turbulence
                float angle = IN.uv.x * 6.2831853;
                float2 cylUV = float2(cos(angle) * 0.75 + sin(angle) * 0.75, v * 1.9) * _NoiseScale;

                float warp = Fbm(cylUV - float2(0.0, t * 0.75));
                float turb = Fbm(cylUV + float2(warp * 1.35, -t * 1.25));

                // Softly fade the silhouette edges so the 3D mesh reads as volumetric smoke/fire
                float3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.posWS));
                float3 normalWS = normalize(IN.normalWS);
                float ndotv = abs(dot(normalWS, viewDirWS));
                float softSilhouette = smoothstep(0.06, 0.48, ndotv + (turb - 0.45) * 0.35);

                // Transition from bright fire near the orb into thick rolling smoke toward the tip
                float heatField = (1.0 - v) + (turb - 0.45) * 0.45;
                float smokeMix = smoothstep(_FireHeight - 0.16, _FireHeight + 0.18, v - (turb - 0.5) * 0.25);

                half4 flameCol = lerp(_MidColor, _CoreColor, smoothstep(0.55, 0.92, heatField));
                flameCol.rgb *= 1.45;

                // Give the thick smoke subtle internal contrast so it doesn't look flat
                half4 smokeCol = _SmokeColor;
                smokeCol.rgb *= (0.72 + turb * 0.65);

                half4 finalCol = lerp(flameCol, smokeCol, smokeMix);

                // Fade softly right at the bottom wrap and at the converging center tip
                float bottomFade = smoothstep(0.0, 0.10, v);
                float tipFade = 1.0 - smoothstep(0.76, 1.0, v + (0.5 - turb) * 0.22);

                finalCol.a *= softSilhouette * bottomFade * tipFade * _OverallAlpha;
                return finalCol;
            }
            ENDHLSL
        }
    }
}
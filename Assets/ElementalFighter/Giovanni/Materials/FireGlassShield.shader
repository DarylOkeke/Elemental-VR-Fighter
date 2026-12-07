Shader "Gio/FireGlassShield"
{
    Properties
    {
        _CoreColor ("White-Hot Core", Color) = (1.0, 0.98, 0.84, 1.0)
        _InnerColor ("Blazing Yellow-Orange", Color) = (1.0, 0.62, 0.08, 1.0)
        _OuterColor ("Deep Crimson-Orange", Color) = (0.88, 0.14, 0.01, 0.96)
        _CenterAlpha ("Center Opacity", Range(0.0, 0.85)) = 0.42
        _RimAlpha ("Rim Opacity", Range(0.2, 1.0)) = 0.94
        _RimWidth ("Flame Border Thickness", Range(0.15, 0.65)) = 0.38
        _FlameSpeed ("Turbulence Speed", Range(0.5, 14.0)) = 4.5
        _NoiseScale ("Flame Detail Scale", Range(1.0, 12.0)) = 3.2
        _WobbleStrength ("Edge Flame Wobble (Meters)", Range(0.0, 0.14)) = 0.055
        _PulseGlow ("Solidify Pulse", Range(0, 1)) = 0
        _DissolveProgress ("Dissolve Progress", Range(0, 1)) = 0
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
            Name "FireShieldVR"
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
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 posOS : TEXCOORD0;
                float3 scaledPos : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _InnerColor;
                half4 _OuterColor;
                float _CenterAlpha;
                float _RimAlpha;
                float _RimWidth;
                float _FlameSpeed;
                float _NoiseScale;
                float _WobbleStrength;
                float _PulseGlow;
                float _DissolveProgress;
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

                // Extract world scale so noise and edge wobble stay uniform in meters (no stretching)
                float4x4 m = GetObjectToWorldMatrix();
                float3 objScale = float3(
                    length(float3(m._m00, m._m10, m._m20)),
                    length(float3(m._m01, m._m11, m._m21)),
                    length(float3(m._m02, m._m12, m._m22))
                );
                float3 safeScale = max(objScale, float3(0.05, 0.05, 0.05));
                float3 scaledPos = IN.positionOS.xyz * safeScale;

                float t = _Time.y * _FlameSpeed;
                float n = ValueNoise(float2(scaledPos.x, scaledPos.y) * _NoiseScale - float2(0.0, t)) - 0.5;
                float radial = saturate(length(IN.positionOS.xy) * 2.0);

                // Uniform world-meter flame wobble around the rim
                float3 dispOS = (IN.normalOS * (n * _WobbleStrength * (0.20 + radial * 0.80))) / safeScale;
                float3 displacedOS = IN.positionOS.xyz + dispOS;

                OUT.posOS = displacedOS;
                OUT.scaledPos = displacedOS * safeScale;
                OUT.positionHCS = TransformObjectToHClip(displacedOS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                // Unstretched upward-flowing FBM turbulence in real-world meters
                float t = _Time.y * _FlameSpeed;
                float2 uv = float2(IN.scaledPos.x, IN.scaledPos.y) * _NoiseScale;
                float warp = Fbm(uv - float2(0.0, t * 0.75));
                float flame = Fbm(uv + float2(warp * 1.4, -t * 1.3));

                // Dissolve cutout with bright ember edge
                float dissolveMask = (flame * 0.72) + ((IN.posOS.y + 0.5) * 0.28);
                float cut = _DissolveProgress * 1.18;
                clip(dissolveMask - cut);
                float burnEdge = (1.0 - smoothstep(0.0, 0.14, dissolveMask - cut)) * step(0.01, _DissolveProgress);

                // Radial distance (0 at center -> 1 at border) prevents squashed-sphere rim stretching
                float radial = saturate(length(IN.posOS.xy) * 2.0);
                float noisyRadial = radial + (flame - 0.5) * 0.24;

                // Soft flame rim band + feathered outer tips
                float rimMask = smoothstep(1.0 - _RimWidth, 0.92, noisyRadial);
                float outerFeather = 1.0 - smoothstep(0.86, 1.02, radial - (flame - 0.5) * 0.14);

                // FireOrb color look: white-hot hazy center -> blazing yellow-orange -> crimson outer edge
                float heat = saturate((1.0 - rimMask) * 0.72 + (flame - 0.30) * 0.90);
                half4 col = lerp(_OuterColor, _InnerColor, smoothstep(0.14, 0.50, heat));
                col = lerp(col, _CoreColor, smoothstep(0.55, 0.86, heat));

                col.rgb *= 1.45;
                col.rgb += _CoreColor.rgb * (_PulseGlow * 0.75 + burnEdge * 1.35);

                // Higher center opacity with turbulent fiery rim
                float alpha = lerp(_CenterAlpha, _RimAlpha, rimMask);
                alpha *= outerFeather;
                alpha = saturate(alpha + (_PulseGlow * 0.25) + (burnEdge * 0.5));
                alpha *= 1.0 - smoothstep(0.78, 1.0, _DissolveProgress);

                col.a = alpha;
                return col;
            }
            ENDHLSL
        }
    }
}
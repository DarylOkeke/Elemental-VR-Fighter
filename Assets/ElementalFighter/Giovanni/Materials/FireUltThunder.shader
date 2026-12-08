Shader "Gio/FireUltThunder"
{
    Properties
    {
        _CoreColor ("Electric White-Cyan Core", Color) = (0.90, 0.98, 1.0, 1.0)
        _GlowColor ("Electric Thunder Blue", Color) = (0.14, 0.56, 1.0, 1.0)
        _OuterColor ("Deep Arc Blue", Color) = (0.04, 0.22, 0.95, 0.85)
        _PulseSpeed ("Voltage Surge Speed", Float) = 18.0
        _CoreThickness ("Core Sharpness", Range(0.05, 0.45)) = 0.20
        _Intensity ("Electric Brightness", Range(1.0, 4.0)) = 2.4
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
            Name "FireUltThunderVR"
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
                half4 _GlowColor;
                half4 _OuterColor;
                float _PulseSpeed;
                float _CoreThickness;
                float _Intensity;
                float _Fade;
            CBUFFER_END

            float Hash11(float p)
            {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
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

                float along = IN.uv.x;
                float across = abs(IN.uv.y - 0.5) * 2.0;

                // High-frequency crackle + downward surging voltage waves
                float surge = 0.5 + 0.5 * sin((along * 26.0) - (_Time.y * _PulseSpeed));
                float flicker = 0.78 + 0.22 * Hash11(floor(_Time.y * 42.0) + floor(along * 18.0));

                // Razor-sharp white-cyan inner filament surrounded by electric blue aura
                float core = 1.0 - smoothstep(0.0, _CoreThickness, across);
                float midGlow = pow(saturate(1.0 - across), 2.1);
                float outerHalo = pow(saturate(1.0 - across), 1.15);

                float3 col = lerp(_OuterColor.rgb, _GlowColor.rgb, midGlow);
                col = lerp(col, _CoreColor.rgb, saturate(core * 1.15 + surge * 0.25 * midGlow));
                col *= _Intensity * flicker * (0.85 + surge * 0.35);

                float alpha = saturate(max(core, outerHalo * 0.85)) * _Fade;
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
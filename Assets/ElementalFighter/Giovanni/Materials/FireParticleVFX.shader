Shader "Gio/FireParticleVFX"
{
    Properties
    {
        _BaseColor ("Tint Color", Color) = (1.0, 1.0, 1.0, 1.0)
        _IsTrail ("Is Trail Ribbon (0=Particle, 1=Ribbon)", Float) = 0.0
        _NoiseScale ("Turbulence Scale", Float) = 4.2
        _ScrollSpeed ("Scroll Speed", Float) = 7.0
        _Intensity ("Brightness Boost", Float) = 1.3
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
            Name "FireParticleVFXVR"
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
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _IsTrail;
                float _NoiseScale;
                float _ScrollSpeed;
                float _Intensity;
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

            float Fbm3(float2 p)
            {
                float total = 0.0;
                float amp = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    total += amp * ValueNoise(p);
                    p = p * 2.05 + float2(11.3, 27.1);
                    amp *= 0.5;
                }
                return total;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float t = _Time.y * _ScrollSpeed;
                float mask = 0.0;

                if (_IsTrail > 0.5)
                {
                    float2 flowUV = float2(IN.uv.x * _NoiseScale - t, IN.uv.y * 2.6);
                    float turb = Fbm3(flowUV);
                    float cross = sin(saturate(IN.uv.y) * 3.14159265);
                    mask = smoothstep(0.16, 0.84, cross * (0.52 + turb * 0.78));
                }
                else
                {
                    float2 centered = IN.uv - float2(0.5, 0.5);
                    float warpX = Fbm3(IN.uv * _NoiseScale + float2(t * 0.25, 2.1)) - 0.5;
                    float warpY = Fbm3(IN.uv * _NoiseScale + float2(5.7, -t * 0.45)) - 0.5;
                    float2 warped = centered + float2(warpX, warpY) * 0.30;

                    float dist = length(warped) * 2.0;
                    float turb = Fbm3(IN.uv * _NoiseScale - float2(0.0, t * 0.5));
                    float soft = saturate(1.0 - dist);
                    mask = soft * soft * smoothstep(0.14, 0.72, turb + soft * 0.38);
                }

                half4 col = _BaseColor * IN.color;
                col.rgb *= _Intensity;
                col.a *= mask;
                return col;
            }
            ENDHLSL
        }
    }
}
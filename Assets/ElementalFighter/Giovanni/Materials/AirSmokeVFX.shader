Shader "Gio/AirSmokeVFX"
{
    Properties
    {
        _BaseColor ("Smoke Tint", Color) = (0.94, 0.97, 1.0, 1.0)
        _IsTrail ("Is Trail Ribbon (0=Puff, 1=Ribbon)", Float) = 0.0
        _NoiseScale ("Fluff Detail Scale", Float) = 3.8
        _ScrollSpeed ("Smoke Drift Speed", Float) = 3.2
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
            Name "AirSmokeVFXVR"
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

            float Fbm3(float2 p)
            {
                float total = 0.0;
                float amp = 0.5;
                for (int i = 0; i < 3; i++)
                {
                    total += amp * ValueNoise(p);
                    p = p * 2.03 + float2(17.1, 31.4);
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
                    float2 flowUV = float2(IN.uv.x * _NoiseScale - t, IN.uv.y * 2.4);
                    float fluff = Fbm3(flowUV);
                    float cross = sin(saturate(IN.uv.y) * 3.14159265);
                    mask = smoothstep(0.18, 0.88, cross * (0.55 + fluff * 0.75));
                }
                else
                {
                    float2 centered = IN.uv - float2(0.5, 0.5);
                    float warpX = Fbm3(IN.uv * _NoiseScale + float2(t * 0.3, 1.7)) - 0.5;
                    float warpY = Fbm3(IN.uv * _NoiseScale + float2(4.3, -t * 0.3)) - 0.5;
                    float2 warped = centered + float2(warpX, warpY) * 0.28;

                    float dist = length(warped) * 2.0;
                    float cloud = Fbm3(IN.uv * (_NoiseScale * 1.2) - float2(0.0, t * 0.25));
                    float soft = saturate(1.0 - dist);
                    mask = soft * soft * smoothstep(0.15, 0.78, cloud + soft * 0.35);
                }

                half4 col = _BaseColor * IN.color;
                col.a *= mask;
                return col;
            }
            ENDHLSL
        }
    }
}
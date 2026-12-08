Shader "Gio/AirUltTornadoFunnel"
{
    Properties
    {
        _CoreColor ("Tornado Inner Mist", Color) = (0.78, 0.88, 0.96, 0.72)
        _FrostGlow ("Frosty Blue Vortex Glow", Color) = (0.42, 0.78, 1.0, 0.85)
        _DarkStormColor ("Dense Outer Wind", Color) = (0.36, 0.44, 0.52, 0.80)
        _SpinSpeed ("Vortex Spin Speed", Float) = 3.8
        _RiseSpeed ("Updraft Speed", Float) = 2.4
        _TwistStrength ("Funnel Wobble Strength", Range(0.0, 1.0)) = 0.44
        _DragLagOffset ("Upper Funnel Drag Offset", Vector) = (0, 0, 0, 0)
        _UnfurlProgress ("Top-Down Unfurl", Range(0, 1)) = 1.0
        _Fade ("Tornado Visibility", Range(0, 1)) = 1.0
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
            Name "AirUltTornadoFunnelVR"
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
                half4 _FrostGlow;
                half4 _DarkStormColor;
                float _SpinSpeed;
                float _RiseSpeed;
                float _TwistStrength;
                float4 _DragLagOffset;
                float _UnfurlProgress;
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
                    p = p * 2.04 + float2(9.3, 17.1);
                    amp *= 0.5;
                }
                return total;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float h = IN.uv.y;
                float t = _Time.y;

                // Continuous organic vortex wobble strongest in the mid-upper column
                float wobbleWeight = sin(h * 3.14159) * 0.85 + h * 0.25;
                float swayX = sin(t * 4.8 + h * 7.5) * _TwistStrength * wobbleWeight;
                float swayZ = cos(t * 4.1 + h * 6.4) * _TwistStrength * wobbleWeight;

                float bandPulse = sin(h * 18.0 - t * 9.0) * 0.06;
                float3 localPos = IN.positionOS.xyz + (IN.normalOS * bandPulse) + float3(swayX, 0.0, swayZ);

                float3 worldPos = TransformObjectToWorld(localPos);

                // World-space drag delay bends the upper funnel smoothly behind the moving base
                float lagCurve = pow(h, 1.35);
                worldPos.x += _DragLagOffset.x * lagCurve;
                worldPos.z += _DragLagOffset.z * lagCurve;

                OUT.uv = IN.uv;
                OUT.posWS = worldPos;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionHCS = TransformWorldToHClip(worldPos);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 n = normalize(IN.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(IN.posWS));
                float ndotv = abs(dot(n, v));

                float u = IN.uv.x;
                float h = IN.uv.y;
                float t = _Time.y;

                // Spiral top-down unfurl mask when the cloud dissolves downward into the tornado
                float unfurlEdge = 1.0 - _UnfurlProgress;
                float unfurlMask = smoothstep(unfurlEdge - 0.14, unfurlEdge + 0.06, h);

                float2 spiralUV = float2(u * 4.0 + h * 2.2 - t * _SpinSpeed * 0.35, h * 4.5 - t * _RiseSpeed * 0.35);
                float warp = Fbm(spiralUV);
                float bands = Fbm(spiralUV * 1.85 + float2(warp * 1.4, -t * 0.8));

                float edgeSoftness = smoothstep(0.04, 0.38, ndotv);
                float verticalFade = smoothstep(0.0, 0.08, h) * (1.0 - smoothstep(0.90, 1.0, h));

                float fresnel = pow(saturate(1.0 - ndotv), 2.0);
                float3 col = lerp(_DarkStormColor.rgb, _CoreColor.rgb, smoothstep(0.25, 0.78, bands));
                col = lerp(col, _FrostGlow.rgb, saturate(fresnel * 0.55 + (1.0 - h) * 0.18));

                float density = smoothstep(0.18, 0.82, bands) * _CoreColor.a;
                float alpha = saturate(density * edgeSoftness * verticalFade * unfurlMask) * _Fade;

                clip(alpha - 0.01);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
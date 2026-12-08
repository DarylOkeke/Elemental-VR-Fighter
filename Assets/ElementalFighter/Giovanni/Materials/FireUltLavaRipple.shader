Shader "Gio/FireUltLavaRipple"
{
    Properties
    {
        _LavaCoreColor ("Molten White-Yellow", Color) = (1.0, 0.94, 0.58, 1.0)
        _LavaMidColor ("Blazing Lava Orange", Color) = (1.0, 0.34, 0.02, 1.0)
        _DirtEdgeColor ("Charred Dirt Border", Color) = (0.16, 0.11, 0.08, 1.0)
        _DirtOuterColor ("Outer Soil Tint", Color) = (0.30, 0.21, 0.14, 1.0)
        _Growth ("Ripple Shoot Progress", Range(0, 1)) = 0.0
        _FadeOut ("Fade Out", Range(0, 1)) = 0.0
        _LavaWidth ("Lava Crack Thinness", Range(0.04, 0.25)) = 0.085
        _RidgeHeight ("3D Dirt Ridge Height", Range(0.0, 0.8)) = 0.34
        _CrackSeed ("Crack Seed", Float) = 0.0
        _FlowSpeed ("Lava Flow Speed", Float) = 2.6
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
            Name "FireUltLavaRippleVR"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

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
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _LavaCoreColor;
                half4 _LavaMidColor;
                half4 _DirtEdgeColor;
                half4 _DirtOuterColor;
                float _Growth;
                float _FadeOut;
                float _LavaWidth;
                float _RidgeHeight;
                float _CrackSeed;
                float _FlowSpeed;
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

            // Deterministic crooked crack path shared by vertex 3D displacement and fragment coloring
            float GetCrackOffset(float v)
            {
                float s = _CrackSeed;
                float coarse = (ValueNoise(float2(v * 5.0 + s, 2.3 + s * 0.7)) - 0.5) * 0.34;
                float mid = (ValueNoise(float2(v * 12.5 + s * 1.9, 7.1)) - 0.5) * 0.16;
                float sharp = (ValueNoise(float2(v * 24.0 + s * 3.1, 13.7)) - 0.5) * 0.07;
                float spread = smoothstep(0.0, 0.12, v);
                return (coarse + mid + sharp) * spread;
            }

            float EvalRidgeHeight(float u, float v)
            {
                float headMask = 1.0 - smoothstep(_Growth - 0.10, _Growth + 0.01, v);
                float baseMask = smoothstep(0.0, 0.06, v);
                float tipTaper = 1.0 - smoothstep(0.75, 1.0, v);

                float distFromCrack = abs((u - 0.5) - GetCrackOffset(v));
                float effLavaW = _LavaWidth * (0.55 + tipTaper * 0.45);
                float dirtOuterW = effLavaW * 2.85;

                // Rise sharply on both edges of the lava fissure, then slope down outward
                float innerRise = smoothstep(effLavaW * 0.55, effLavaW * 1.35, distFromCrack);
                float outerFall = 1.0 - smoothstep(effLavaW * 1.35, dirtOuterW, distFromCrack);
                float clumpyRock = 0.55 + 0.85 * ValueNoise(float2(u * 14.0 + _CrackSeed, v * 22.0 + _CrackSeed));

                float mound = innerRise * outerFall * clumpyRock;
                return mound * _RidgeHeight * headMask * baseMask * (0.45 + 0.55 * tipTaper) * (1.0 - _FadeOut);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                float hCenter = EvalRidgeHeight(IN.uv.x, IN.uv.y);
                float hRight = EvalRidgeHeight(IN.uv.x + 0.03, IN.uv.y);
                float hForward = EvalRidgeHeight(IN.uv.x, IN.uv.y + 0.02);

                float3 displacedOS = IN.positionOS.xyz;
                displacedOS.y += hCenter;

                // Approximate 3D normal from ridge slope so raised dirt catches scene lighting
                float3 localNormal = normalize(float3((hCenter - hRight) * 7.5, 1.0, (hCenter - hForward) * 3.0));

                OUT.uv = IN.uv;
                OUT.normalWS = TransformObjectToWorldNormal(localNormal);
                OUT.positionHCS = TransformObjectToHClip(displacedOS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float u = IN.uv.x;
                float v = IN.uv.y;

                float headMask = 1.0 - smoothstep(_Growth - 0.08, _Growth + 0.01, v);
                float baseMask = smoothstep(0.0, 0.06, v);
                float tipTaper = 1.0 - smoothstep(0.75, 1.0, v);

                float distFromCrack = abs((u - 0.5) - GetCrackOffset(v));

                float lavaNoise = ValueNoise(float2(u * 12.0 + _CrackSeed, v * 16.0 - _Time.y * _FlowSpeed));
                float dirtNoise = ValueNoise(float2(u * 18.0 + 3.1 + _CrackSeed, v * 30.0 + 5.7));

                float effectiveLavaW = _LavaWidth * (0.55 + tipTaper * 0.45);
                float dirtBandW = effectiveLavaW * 2.85;

                float lavaMask = 1.0 - smoothstep(effectiveLavaW * 0.35, effectiveLavaW + (lavaNoise * 0.035), distFromCrack);
                float hotCore = 1.0 - smoothstep(0.0, effectiveLavaW * 0.45, distFromCrack);
                float dirtMask = 1.0 - smoothstep(effectiveLavaW * 0.75, dirtBandW + (dirtNoise - 0.5) * 0.12, distFromCrack);

                // Light the raised 3D dirt ridges while keeping the molten fissure self-illuminated
                float3 n = normalize(IN.normalWS);
                Light mainLight = GetMainLight();
                float ndotl = saturate(dot(n, mainLight.direction));
                float3 dirtLight = (mainLight.color * (ndotl * 0.85 + 0.20)) + SampleSH(n) * 0.55;

                float3 dirtCol = lerp(_DirtEdgeColor.rgb, _DirtOuterColor.rgb, dirtNoise) * dirtLight;
                float3 lavaCol = lerp(_LavaMidColor.rgb, _LavaCoreColor.rgb, saturate(hotCore * 0.82 + lavaNoise * 0.42)) * 1.95;

                float3 col = lerp(dirtCol, lavaCol, lavaMask);
                float alpha = saturate(max(dirtMask * 0.96, lavaMask)) * headMask * baseMask * (1.0 - _FadeOut);

                clip(alpha - 0.02);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
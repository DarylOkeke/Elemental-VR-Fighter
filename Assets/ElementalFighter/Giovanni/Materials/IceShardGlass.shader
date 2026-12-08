Shader "Gio/IceShardGlass"
{
    Properties
    {
        _CoreColor ("Ice Glass Core", Color) = (0.52, 0.86, 1.0, 0.38)
        _RimColor ("Crystal Edge Glow", Color) = (0.90, 0.98, 1.0, 0.95)
        _SpecColor ("Glass Highlight", Color) = (1.0, 1.0, 1.0, 1.0)
        _FresnelPower ("Edge Sharpness", Range(0.5, 5.0)) = 2.0
        _SpecPower ("Specular Tightness", Range(4.0, 96.0)) = 42.0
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
            Name "IceShardGlassVR"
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
                float3 posWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _RimColor;
                half4 _SpecColor;
                float _FresnelPower;
                float _SpecPower;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                OUT.posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionHCS = TransformWorldToHClip(OUT.posWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 n = normalize(IN.normalWS);
                float3 v = normalize(GetWorldSpaceViewDir(IN.posWS));
                float ndotv = abs(dot(n, v));

                // Translucent glass interior with crisp bright crystal edges
                float fresnel = pow(saturate(1.0 - ndotv), _FresnelPower);

                // Sharp icy glint from overhead light
                float3 lightDir = normalize(float3(0.35, 0.85, 0.40));
                float3 halfVec = normalize(lightDir + v);
                float spec = pow(saturate(abs(dot(n, halfVec))), _SpecPower);

                float3 col = lerp(_CoreColor.rgb, _RimColor.rgb, fresnel);
                col += _SpecColor.rgb * (spec * 1.15);

                float alpha = lerp(_CoreColor.a, _RimColor.a, fresnel);
                alpha = saturate(alpha + spec * 0.45);

                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
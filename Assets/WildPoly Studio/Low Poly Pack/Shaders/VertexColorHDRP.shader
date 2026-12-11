Shader "WildPoly Studio/VertexColorHDRP"
{
    Properties
    {
        [Header(Base)]
        _Color("Base Color", Color) = (1,1,1,1)
        [Toggle] _UseVertexColor("Use Vertex Color", Float) = 1
        _Brightness("Brightness", Range(0,4)) = 1

        [Header(Lighting)]
        _LightStrength("Light Strength", Range(0,1)) = 0.08
        _ShadowStrength("Shadow Strength", Range(0,1)) = 1

        [Header(Environment Coloring)]
        [Toggle] _UseTerrainTint("Terrain Tint", Float) = 0
        _TopColor("Top Color", Color) = (1,1,1,1)
        _SideColor("Side Color", Color) = (0.75,0.75,0.75,1)
        _TopBlend("Top Blend", Range(0.01,8)) = 2
    }

    // HDRP-only shader. Compiles when HDRP package is installed.
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "HDRenderPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "ForwardOnly" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _TopColor;
                float4 _SideColor;
                float _UseVertexColor;
                float _Brightness;
                float _LightStrength;
                float _ShadowStrength;
                float _UseTerrainTint;
                float _TopBlend;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float3 baseColor = lerp(
                    _Color.rgb,
                    _Color.rgb * input.color.rgb,
                    _UseVertexColor);

                float up = saturate(pow(abs(input.normalWS.y), _TopBlend));
                float3 terrainColor = lerp(_SideColor.rgb, _TopColor.rgb, up);
                baseColor = lerp(baseColor, terrainColor, _UseTerrainTint);
                baseColor *= _Brightness;

                // Soft stylized lighting without depending on HDRP light loops.
                float3 n = normalize(input.normalWS);
                float ndl = saturate(dot(n, float3(0.3, 0.85, 0.25)));
                float lightTerm = lerp(1.0, ndl, _LightStrength);
                float3 finalColor = baseColor * lightTerm;

                return float4(finalColor, 1);
            }
            ENDHLSL
        }
    }

    FallBack Off
}

Shader "WildPoly Studio/VertexColor"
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

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

        Pass
        {
            Name "UniversalForward"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half4 _TopColor;
                half4 _SideColor;
                half _UseVertexColor;
                half _Brightness;
                half _LightStrength;
                half _ShadowStrength;
                half _UseTerrainTint;
                half _TopBlend;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                half4 color : COLOR;
                half fogFactor : TEXCOORD1;
                float4 shadowCoord : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = vertexInput.positionCS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = input.color;
                output.shadowCoord = GetShadowCoord(vertexInput);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 baseColor = lerp(
                    _Color.rgb,
                    _Color.rgb * input.color.rgb,
                    _UseVertexColor);

                half up = saturate(pow(abs(input.normalWS.y), _TopBlend));
                half3 terrainColor = lerp(_SideColor.rgb, _TopColor.rgb, up);
                baseColor = lerp(baseColor, terrainColor, _UseTerrainTint);
                baseColor *= _Brightness;

                Light mainLight = GetMainLight(input.shadowCoord);
                half ndl = saturate(dot(normalize(input.normalWS), mainLight.direction));
                half lightTerm = lerp(1.0h, ndl, _LightStrength);
                half shadow = lerp(1.0h, mainLight.shadowAttenuation, _ShadowStrength);

                half3 finalColor = baseColor * lightTerm * shadow;
                finalColor = MixFog(finalColor, input.fogFactor);
                return half4(finalColor, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }

        Pass
        {
            Name "ForwardBase"
            Tags { "LightMode"="ForwardBase" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            fixed4 _Color;
            fixed4 _TopColor;
            fixed4 _SideColor;

            float _UseVertexColor;
            float _Brightness;
            float _LightStrength;
            float _ShadowStrength;
            float _UseTerrainTint;
            float _TopBlend;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldNormal : TEXCOORD0;
                fixed4 color : COLOR;
                SHADOW_COORDS(1)
                UNITY_FOG_COORDS(2)
            };

            v2f vert(appdata v)
            {
                v2f o;

                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.color = v.color;

                TRANSFER_SHADOW(o);
                UNITY_TRANSFER_FOG(o,o.pos);

                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed3 baseColor = lerp(
                    _Color.rgb,
                    _Color.rgb * i.color.rgb,
                    _UseVertexColor);

                float up = saturate(pow(abs(i.worldNormal.y), _TopBlend));

                fixed3 terrainColor =
                    lerp(_SideColor.rgb, _TopColor.rgb, up);

                baseColor = lerp(
                    baseColor,
                    terrainColor,
                    _UseTerrainTint);

                baseColor *= _Brightness;

                float3 n = normalize(i.worldNormal);

                float ndl = saturate(dot(n, _WorldSpaceLightPos0.xyz));

                float lightTerm = lerp(1.0, ndl, _LightStrength);

                float shadow = SHADOW_ATTENUATION(i);
                shadow = lerp(1.0, shadow, _ShadowStrength);

                fixed3 finalColor = baseColor * lightTerm * shadow;

                UNITY_APPLY_FOG(i.fogCoord, finalColor);

                return fixed4(finalColor,1);
            }
            ENDCG
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }

            ZWrite On

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"

            struct v2f
            {
                V2F_SHADOW_CASTER;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }

    FallBack "Diffuse"
}

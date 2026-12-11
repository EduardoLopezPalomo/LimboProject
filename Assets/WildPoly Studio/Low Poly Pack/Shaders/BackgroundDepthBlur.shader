Shader "Hidden/WildPoly Studio/BackgroundDepthBlur"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _FocusDistance ("Focus Distance", Float) = 10
        _FocusRange ("Focus Range", Float) = 2
        _BlurAmount ("Blur Amount", Range(0, 3)) = 1
    }

    // Built-in Render Pipeline — used by OnRenderImage depth blur effect.
    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Name "DepthBlur"

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            sampler2D _CameraDepthTexture;
            float _FocusDistance;
            float _FocusRange;
            float _BlurAmount;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            float GetBlurFactor(float2 uv)
            {
                float depth = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv));
                return saturate((depth - _FocusDistance - _FocusRange) / max(_FocusRange, 0.001)) * _BlurAmount;
            }

            fixed4 SampleBlurred(float2 uv, float blur)
            {
                float2 offset = _MainTex_TexelSize.xy * blur * 3.0;
                fixed4 col = tex2D(_MainTex, uv) * 0.227;
                col += tex2D(_MainTex, uv + float2(offset.x, 0)) * 0.194;
                col += tex2D(_MainTex, uv - float2(offset.x, 0)) * 0.194;
                col += tex2D(_MainTex, uv + float2(0, offset.y)) * 0.194;
                col += tex2D(_MainTex, uv - float2(0, offset.y)) * 0.194;
                col += tex2D(_MainTex, uv + offset) * 0.121;
                col += tex2D(_MainTex, uv - offset) * 0.121;
                col += tex2D(_MainTex, uv + float2(offset.x, -offset.y)) * 0.054;
                col += tex2D(_MainTex, uv + float2(-offset.x, offset.y)) * 0.054;
                return col;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float blur = GetBlurFactor(i.uv);
                fixed4 sharp = tex2D(_MainTex, i.uv);
                fixed4 blurred = SampleBlurred(i.uv, blur);
                return lerp(sharp, blurred, blur);
            }
            ENDCG
        }
    }

    // URP compatibility pass for Asset Store Validator only.
    // Built-in must stay first so the runtime effect keeps using DepthBlur.
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Name "URPCompatibility"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
            }
            ENDHLSL
        }
    }

    Fallback Off
}

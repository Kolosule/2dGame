Shader "Game/2D/Player Team Accent"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        [PerRendererData] _TeamMask ("Clothing mask (R=robe, G=hood)", 2D) = "black" {}
        _RobeColor ("Robe color", Color) = (0.6509804, 0.019607844, 0.019607844, 1)
        _HoodColor ("Hood color", Color) = (0.91764706, 0.5176471, 0.5176471, 1)
        _RecolorWeight ("Recolor weight", Range(0,1)) = 0
        [PerRendererData] _HitFlash ("White flash", Range(0,1)) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
        TEXTURE2D(_TeamMask); SAMPLER(sampler_TeamMask);
        CBUFFER_START(UnityPerMaterial)
            half4 _RobeColor;
            half4 _HoodColor;
            half _RecolorWeight;
            half _HitFlash;
        CBUFFER_END

        struct Attributes
        {
            COMMON_2D_INPUTS
            half4 color : COLOR;
        };
        struct Varyings
        {
            COMMON_2D_LIT_OUTPUTS
            half4 color : COLOR;
        };

        Varyings BodyVertex(Attributes v)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            SetUpSpriteInstanceProperties();
            o.positionCS = TransformObjectToHClip(UnityFlipSprite(v.positionOS, unity_SpriteProps.xy));
            o.lightingUV = ComputeScreenPos(o.positionCS / o.positionCS.w).xy;
            o.uv = v.uv;
            o.color = v.color * unity_SpriteColor;
            return o;
        }

        half4 BodyColor(Varyings i)
        {
            half4 art = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
            half2 mask = SAMPLE_TEXTURE2D(_TeamMask, sampler_TeamMask, i.uv).rg * _RecolorWeight;
            // Normalize against the compressed flat-fill linear peaks (#2675E8/#2675E7 and #6891E6)
            // so flat fills saturate to 1.0 (exact target hex) while anti-aliased borders shade cleanly toward black.
            half peak = max(art.r, max(art.g, art.b));
            half robeShade = saturate(peak / 0.795h);
            half hoodShade = saturate(peak / 0.785h);
            art.rgb = lerp(art.rgb, _RobeColor.rgb * robeShade, mask.r);
            art.rgb = lerp(art.rgb, _HoodColor.rgb * hoodShade, mask.g);
            art.rgb = lerp(art.rgb, half3(1,1,1), _HitFlash);
            return art * i.color;
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex BodyVertex
            #pragma fragment LitBody
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/CombinedShapeLightShared.hlsl"

            half4 LitBody(Varyings i) : SV_Target
            {
                half4 color = BodyColor(i);
                SurfaceData2D surface;
                InputData2D input;
                InitializeSurfaceData(color.rgb, color.a, surface);
                InitializeInputData(i.uv, i.lightingUV, input);
                return CombinedShapeLightShared(surface, input);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="NormalsRendering" }
            HLSLPROGRAM
            #pragma vertex NormalVertex
            #pragma fragment BodyNormal
            #pragma multi_compile_instancing

            Varyings NormalVertex(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o = BodyVertex(v);
                o.color.rgb = TransformObjectToWorldNormal(v.normal) * 0.5h + 0.5h;
                return o;
            }
            half4 BodyNormal(Varyings i) : SV_Target
            {
                half alpha = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a * i.color.a;
                return half4(i.color.rgb, alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex BodyVertex
            #pragma fragment ForwardBody
            #pragma multi_compile_instancing
            half4 ForwardBody(Varyings i) : SV_Target { return BodyColor(i); }
            ENDHLSL
        }
    }
}

Shader "E_Virtual/CrowdSway"
{
    // Torcida da CenaArena: URP Unlit com alpha clip + balanco/pulo feito no vertex shader.
    // Mantem os mesmos nomes de propriedade do URP/Unlit (_BaseMap, _BaseColor, _Cutoff),
    // entao URPUnlitTextureSwitcher e CrowdCheerSequencer continuam funcionando.
    Properties
    {
        [MainTexture] _BaseMap("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0,1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("Cull", Float) = 2

        _BounceHeight("Pulo: altura (m)", Float) = 0.14
        _BounceSpeed("Pulo: velocidade (Hz)", Float) = 1.6
        _BounceCoverage("Pulo: parte da torcida que pula", Range(0,1)) = 0.25
        _SwayAmount("Balanco lateral (m)", Float) = 0.02
        _SwaySpeed("Balanco: velocidade", Float) = 1.3
        _NoiseSize("Tamanho do ruido (m)", Float) = 1.5
        _CheerLift("Comemoracao: subida (m)", Float) = 0.25
    }

    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4  _BaseColor;
            half   _Cutoff;
            float  _BounceHeight;
            float  _BounceSpeed;
            float  _BounceCoverage;
            float  _SwayAmount;
            float  _SwaySpeed;
            float  _NoiseSize;
            float  _CheerLift;
        CBUFFER_END

        // Global: CrowdCheerSway.cs escreve aqui (0 = normal, 1 = comemorando).
        float _CrowdCheer;

        float Hash12(float2 p)
        {
            float3 p3 = frac(float3(p.xyx) * 0.1031);
            p3 += dot(p3, p3.yzx + 33.33);
            return frac((p3.x + p3.y) * p3.z);
        }

        // Ruido de valor continuo: cada carta recebe um valor proprio sem precisar de dado por carta.
        float VNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = Hash12(i);
            float b = Hash12(i + float2(1, 0));
            float c = Hash12(i + float2(0, 1));
            float d = Hash12(i + float2(1, 1));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        // Tudo em metros no espaco do mundo (a malha original e pequena e escalada ~100x no objeto).
        float3 CrowdOffset(float3 posWS, float3 nrmWS)
        {
            float2 q  = (posWS.xz + posWS.y * float2(0.73, -0.41)) / max(_NoiseSize, 0.05);
            float  n1 = VNoise(q);
            float  n2 = VNoise(q * 1.7 + 17.3);
            float  t  = _Time.y;

            // Pulo (era "01 Up"/"02 Up"): so uma parte das cartas, subindo ~0,14 m e voltando.
            float lo   = 1.0 - _BounceCoverage;
            float mask = smoothstep(lo, min(1.0, lo + 0.15), n1);
            float hop  = pow(saturate(sin(t * _BounceSpeed * 6.2831853 + n2 * 37.0)), 3.0);
            float up   = mask * hop * _BounceHeight * (0.5 + 0.5 * n2);

            // Balanco lateral leve, na direcao da largura da carta.
            float3 right = cross(float3(0, 1, 0), nrmWS);
            right = right / max(length(right), 1e-4);
            float side = sin(t * _SwaySpeed + n2 * 6.2831853) * _SwayAmount;

            // Comemoracao (substitui o "03 Up" de forma simplificada: sobe a carta toda).
            float cheer = _CrowdCheer * _CheerLift * (0.6 + 0.4 * sin(t * 10.0 + n1 * 12.0));

            return float3(0, up + cheer, 0) + right * side;
        }

        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
        struct Varyings   { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float fogCoord : TEXCOORD1; };

        Varyings Vert(Attributes IN)
        {
            Varyings OUT;
            float3 pWS = TransformObjectToWorld(IN.positionOS.xyz);
            float3 nWS = TransformObjectToWorldNormal(IN.normalOS);
            pWS += CrowdOffset(pWS, nWS);
            OUT.positionCS = TransformWorldToHClip(pWS);
            OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
            OUT.fogCoord = ComputeFogFactor(OUT.positionCS.z);
            return OUT;
        }
        ENDHLSL

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            ZWrite On
            AlphaToMask On

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            half4 Frag(Varyings IN) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv) * _BaseColor;
                clip(c.a - _Cutoff);
                c.rgb = MixFog(c.rgb, IN.fogCoord);
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull [_Cull]
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag

            half Frag(Varyings IN) : SV_Target
            {
                half a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).a * _BaseColor.a;
                clip(a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }
    }
    Fallback Off
}

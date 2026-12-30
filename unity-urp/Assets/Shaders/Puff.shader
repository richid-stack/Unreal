// Unlit soft sprite for fire, smoke, sparks and scorch marks: texture x particle colour x tint.
// _Dst picks the blend: 10 lays it over the scene (smoke), 1 adds light to it (fire).
Shader "Night/Puff"
{
    Properties
    {
        _MainTex ("Sprite", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Dst ("Destination blend", Float) = 10
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha [_Dst]
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Dst;
            CBUFFER_END

            struct In { float4 at : POSITION; float2 uv : TEXCOORD0; float4 tint : COLOR; };
            struct Out { float4 at : SV_POSITION; float2 uv : TEXCOORD0; float4 tint : COLOR; };

            Out vert(In i)
            {
                Out o;
                o.at = TransformObjectToHClip(i.at.xyz);
                o.uv = i.uv;
                o.tint = i.tint;
                return o;
            }

            half4 frag(Out i) : SV_Target
            {
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * i.tint * _Color;
            }
            ENDHLSL
        }
    }
}

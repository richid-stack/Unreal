Shader "Night/Beam"
{
    Properties { _Color ("Colour", Color) = (1, 0.93, 0.75, 0.065) }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 _Color;
            struct V2F { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            V2F vert(float4 p : POSITION, float2 uv : TEXCOORD0) { V2F o; o.pos = TransformObjectToHClip(p.xyz); o.uv = uv; return o; }
            half4 frag(V2F i) : SV_Target { float fade = 1 - i.uv.x; return half4(_Color.rgb, _Color.a * fade * fade); }
            ENDHLSL
        }
    }
}

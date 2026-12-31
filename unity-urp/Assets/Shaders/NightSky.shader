Shader "Night/Sky"
{
    Properties { _Moon ("Direction to the moon", Vector) = (0, 0.4, 0.9, 0) }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "SkyColor.hlsl"
            float4 _Moon;
            struct V2F { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            V2F vert(float4 p : POSITION) { V2F o; o.pos = TransformObjectToHClip(p.xyz); o.dir = p.xyz; return o; }

            float Hash(float3 p) { p = frac(p * 0.3183 + 0.1); p *= 17; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }

            half4 frag(V2F i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float up = saturate(d.y);
                float3 moon = normalize(_Moon.xyz);
                float3 col = NightSkyColour(d, moon);
                float3 cell = d * 240;
                float h = Hash(floor(cell));
                float star = step(0.992, h) * smoothstep(0.42, 0.1, length(frac(cell) - 0.5));
                col += star * (h - 0.992) * 90 * smoothstep(0.02, 0.25, up);
                float m = dot(d, moon);
                float3 face = d * 90;
                float crater = 0.82 + 0.18 * sin(face.x * 1.7 + sin(face.y * 2.3)) * sin(face.z * 2.1 + face.y);
                col += smoothstep(0.99975, 0.99985, m) * float3(1.5, 1.55, 1.6) * crater;
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}

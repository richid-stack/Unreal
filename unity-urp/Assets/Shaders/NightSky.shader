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
            float4 _Moon;
            struct V2F { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            V2F vert(float4 p : POSITION) { V2F o; o.pos = TransformObjectToHClip(p.xyz); o.dir = p.xyz; return o; }

            float Hash(float3 p) { p = frac(p * 0.3183 + 0.1); p *= 17; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }

            half4 frag(V2F i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float up = saturate(d.y);
                // Deep blue overhead, a paler haze sitting on the sea.
                float3 col = lerp(float3(0.045, 0.075, 0.13), float3(0.004, 0.008, 0.026), pow(up, 0.45));
                float3 cell = d * 240;
                float h = Hash(floor(cell));
                float star = step(0.992, h) * smoothstep(0.42, 0.1, length(frac(cell) - 0.5));
                col += star * (h - 0.992) * 90 * smoothstep(0.02, 0.25, up);
                float m = dot(d, normalize(_Moon.xyz));
                float3 face = d * 90;
                float crater = 0.82 + 0.18 * sin(face.x * 1.7 + sin(face.y * 2.3)) * sin(face.z * 2.1 + face.y);
                col += smoothstep(0.99975, 0.99985, m) * float3(1.5, 1.55, 1.6) * crater;
                col += pow(saturate(m), 180) * float3(0.09, 0.11, 0.16) + pow(saturate(m), 12) * float3(0.02, 0.028, 0.05);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}

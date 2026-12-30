Shader "Game/Water"
{
    Properties
    {
        _Color ("Water colour", Color) = (0.01, 0.16, 0.2, 0.45)
        [NoScaleOffset] _Cube ("Reflection", Cube) = "black" {}
        _Centre ("Reflection box centre", Vector) = (0, 2, 0, 0)
        _Size ("Reflection box size", Vector) = (30, 12, 30, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/EntityLighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURECUBE(_Cube); SAMPLER(sampler_Cube);
            float4 _Cube_HDR, _Color, _Centre, _Size;
            float4 _Swimmer;   // where someone is in the water (x, z) and how much he stirs it (w), set by the game

            struct V2F { float4 pos : SV_POSITION; float3 world : TEXCOORD0; float fog : TEXCOORD1; float4 screen : TEXCOORD2; };

            V2F vert(float4 p : POSITION)
            {
                V2F o;
                o.world = TransformObjectToWorld(p.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.fog = ComputeFogFactor(o.pos.z);
                o.screen = ComputeScreenPos(o.pos);
                return o;
            }

            // Slope of a few crossing ripples.
            float2 Wave(float2 p, float2 dir, float freq, float speed, float height)
            {
                return dir * cos(dot(p, dir) * freq + _Time.y * speed) * freq * height;
            }

            half4 frag(V2F i) : SV_Target
            {
                float2 p = i.world.xz;
                float2 slope = Wave(p, float2(0.8, 0.6), 3.1, 1.3, 0.0035) + Wave(p, float2(-0.5, 0.86), 4.7, 1.9, 0.0022)
                             + Wave(p, float2(0.2, -0.98), 8.3, 2.6, 0.001) + Wave(p, float2(-0.95, -0.3), 12.9, 3.1, 0.0005);
                // Rings spreading from whoever is in the water.
                float2 from = p - _Swimmer.xy;
                float dist = max(length(from), 0.001);
                float ring = cos(dist * 17 - _Time.y * 9) * exp(-dist * 1.3) * _Swimmer.w;
                slope += from / dist * ring * 0.16;
                float3 n = normalize(float3(-slope.x, 1, -slope.y));
                float3 v = normalize(GetCameraPositionWS() - i.world);
                float3 r = reflect(-v, n);
                r.y = max(r.y, 0.02);
                // Box-project the reflection so the house lands where it should.
                float3 far = (_Centre.xyz + sign(r) * _Size.xyz * 0.5 - i.world) / r;
                float t = min(far.x, min(far.y, far.z));
                float3 dir = i.world + r * t - _Centre.xyz;
                float3 refl = DecodeHDREnvironment(SAMPLE_TEXTURECUBE(_Cube, sampler_Cube, dir), _Cube_HDR);
                float fresnel = 0.04 + 0.96 * pow(1 - saturate(dot(n, v)), 5);
                // How much water the eye looks through here: what lies deep is dimmed and tinted.
                float behind = LinearEyeDepth(SampleSceneDepth(i.screen.xy / i.screen.w), _ZBufferParams);
                float thick = max(0, behind - i.screen.w);
                float body = saturate(_Color.a * 0.5 + 0.6 * (1 - exp(-thick * 1.1)));
                float a = saturate(body + fresnel);
                float3 col = (_Color.rgb * body * (1 - fresnel) + refl * saturate(fresnel * 2.2)) / max(a, 0.001);
                // A thin bright line where the water meets a body or a wall, and glints on the ripples.
                float foam = (1 - smoothstep(0.0, 0.09, thick)) * 0.55;
                float glint = saturate((slope.x + slope.y) * 14 - 0.35) * 0.18 + saturate(ring * 2.5) * 0.25;
                col += (foam + glint) * float3(0.55, 0.8, 0.9);
                a = saturate(a + foam * 0.6 + glint);
                return half4(MixFog(col, i.fog), a);
            }
            ENDHLSL
        }
    }
}

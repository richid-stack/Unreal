Shader "Game/Sea"
{
    Properties
    {
        _Color ("Deep water", Color) = (0.006, 0.035, 0.05, 1)
        [NoScaleOffset] _Cube ("Sky", Cube) = "black" {}
        _Shore ("Where the water meets the sand (z)", Float) = 9
        _Moon ("Direction to the moon", Vector) = (0.4, 0.35, 0.85, 0)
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

            TEXTURECUBE(_Cube); SAMPLER(sampler_Cube);
            float4 _Color, _Moon, _Swimmer;
            float _Shore;

            struct V2F { float4 pos : SV_POSITION; float3 world : TEXCOORD0; float fog : TEXCOORD1; };

            V2F vert(float4 p : POSITION)
            {
                V2F o;
                o.world = TransformObjectToWorld(p.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }

            float2 Wave(float2 p, float2 dir, float freq, float speed, float height)
            {
                return dir * cos(dot(p, dir) * freq + _Time.y * speed) * freq * height;
            }

            half4 frag(V2F i) : SV_Target
            {
                float2 p = i.world.xz;
                float2 slope = Wave(p, float2(0.1, -0.99), 0.7, 1.4, 0.06) + Wave(p, float2(-0.4, -0.92), 1.3, 1.8, 0.022)
                             + Wave(p, float2(0.7, -0.71), 2.9, 2.4, 0.007) + Wave(p, float2(-0.9, -0.3), 6.3, 3.1, 0.0022)
                             + Wave(p, float2(0.95, 0.3), 11.0, 3.7, 0.0009);
                float2 from = p - _Swimmer.xy;
                float dist = max(length(from), 0.001);
                float ring = cos(dist * 17 - _Time.y * 9) * exp(-dist * 1.3) * _Swimmer.w;
                slope += from / dist * ring * 0.16;
                float3 n = normalize(float3(-slope.x, 1, -slope.y));
                float3 v = normalize(GetCameraPositionWS() - i.world);
                float3 r = reflect(-v, n);
                r.y = abs(r.y) + 0.02;
                float3 sky = SAMPLE_TEXTURECUBE(_Cube, sampler_Cube, r).rgb * 0.7;
                float fresnel = 0.03 + 0.97 * pow(1 - saturate(dot(n, v)), 5);
                // The moon's path across the water.
                float moon = pow(saturate(dot(r, normalize(_Moon.xyz))), 260) * 3.5;
                float3 col = lerp(_Color.rgb, sky + float3(0.01, 0.025, 0.05), saturate(fresnel)) + moon * float3(0.7, 0.82, 1);
                // Surf: ragged lines of foam rolling up to the sand.
                float out_ = i.world.z - _Shore;
                float wobble = sin(p.x * 0.55 + _Time.y * 0.7) * 0.45 + sin(p.x * 1.9 - _Time.y) * 0.18 + sin(p.x * 5.3 + _Time.y * 1.7) * 0.06;
                float surf = frac((out_ + wobble) / 3.2 + _Time.y * 0.16);
                float foam = smoothstep(0.78, 0.97, surf) * (1 - smoothstep(0.5, 7, out_));
                foam += 1 - smoothstep(0.1, 0.75, out_ + wobble * 0.7);
                foam = saturate(foam) * (0.65 + 0.35 * sin(p.x * 13 + sin(p.y * 9)) * sin(p.y * 11));
                col = lerp(col, float3(0.26, 0.33, 0.42), foam);
                float a = saturate(0.35 + out_ * 0.09 + fresnel + foam);
                return half4(MixFog(col, i.fog), a);
            }
            ENDHLSL
        }
    }
}

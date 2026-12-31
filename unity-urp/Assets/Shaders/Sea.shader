// The Atlantic at night: a real wave surface that rolls in, breaks, runs up the sand and drains back.
Shader "Game/Sea"
{
    Properties
    {
        [NoScaleOffset] _Ripples ("Ripple normals", 2D) = "bump" {}
        [NoScaleOffset] _Foam ("Foam", 2D) = "black" {}
        _Shore ("Where still water meets the sand (z)", Float) = 9
        _Moon ("Direction to the moon", Vector) = (0, 0.4, 0.9, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On
            Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "SkyColor.hlsl"

            TEXTURE2D(_Ripples); SAMPLER(sampler_Ripples);
            TEXTURE2D(_Foam); SAMPLER(sampler_Foam);
            float4 _Moon, _Swimmer;
            float4 _Lamps[4];   // lamps riding offshore
            float _Shore;
            float4 _Hulls[5], _HullWays[5];   // x, z, height, half length; and which way each points

            struct V2F { float4 pos : SV_POSITION; float3 world : TEXCOORD0; float4 wave : TEXCOORD1; float fog : TEXCOORD2; };

            // One long wave: adds its height and slope. dir is the way it travels.
            void Swell(float2 p, float2 dir, float len, float height, inout float y, inout float2 slope)
            {
                float k = 6.2831853 / len;
                float a = k * dot(p, dir) - sqrt(9.8 * k) * _Time.y;
                // Sharpened crests and wide troughs.
                float s = sin(a) * 0.5 + 0.5;
                y += height * (2 * pow(s, 1.6) - 0.85);
                slope += dir * height * k * 1.6 * pow(s, 0.6) * cos(a);
            }

            // Height of the surface; also the slope and how much this spot is breaking.
            float Surface(float2 p, out float2 slope, out float breaking, out float swash)
            {
                slope = 0;
                float y = 0, out_ = p.y - _Shore;
                float open = saturate((out_ - 1) / 22);
                float calm = saturate((distance(p, _Swimmer.xy) - 1.5) / 4 + (1 - saturate(_Swimmer.w * 4)));
                float big = open * lerp(0.3, 1, calm);
                Swell(p, float2(0.08, -0.997), 19, 0.17 * big, y, slope);
                Swell(p, float2(-0.34, -0.94), 11, 0.085 * big, y, slope);
                Swell(p, float2(0.42, -0.91), 6.3, 0.04 * big, y, slope);
                Swell(p, float2(-0.8, -0.6), 3.4, 0.018 * big, y, slope);
                // Breakers: a line of water that rears up as it comes into the shallows and topples.
                float wobble = sin(p.x * 0.21) * 1.3 + sin(p.x * 0.057 + 2) * 2.2;
                float phase = frac((out_ + wobble * 0.55) / 9 + _Time.y * 0.17);
                float ridge = exp(-pow((phase - 0.5) * 7, 2));
                float zone = smoothstep(0.5, 3, out_) * (1 - smoothstep(7, 13, out_));
                float h = 0.2 * zone * lerp(0.35, 1, calm);
                y += ridge * h;
                slope.y += -2 * 49 * (phase - 0.5) / 9 * ridge * h;
                // The foam rides just behind the crest (seaward side) and is left trailing.
                breaking = zone * smoothstep(0.44, 0.52, phase) * (1 - smoothstep(0.55, 0.95, phase));
                // The sheet of water that runs up the sand and slides back.
                float beat = frac(_Time.y * 0.17 + wobble * 0.55 / 9);
                swash = smoothstep(0.0, 0.3, beat) * (1 - smoothstep(0.3, 1.0, beat));
                y += (swash * 0.13 - 0.05 + 0.012 * sin(p.x * 1.7 + _Time.y)) * (1 - smoothstep(0, 4, out_));
                return y;
            }

            V2F vert(float4 p : POSITION)
            {
                V2F o;
                float3 w = TransformObjectToWorld(p.xyz);
                float2 slope; float breaking, swash;
                w.y += Surface(w.xz, slope, breaking, swash);
                o.world = w;
                o.wave = float4(slope, breaking, swash);
                o.pos = TransformWorldToHClip(w);
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }

            float2 Ripple(float2 uv) { return SAMPLE_TEXTURE2D(_Ripples, sampler_Ripples, uv).xy * 2 - 1; }

            half4 frag(V2F i) : SV_Target
            {
                float2 p = i.world.xz;
                float t = _Time.y;
                // No sea inside a boat: inside the outline of a hull, below its rim, nothing is drawn.
                for (int h = 0; h < 5; h++)
                {
                    if (_Hulls[h].w < 0.1) continue;
                    float2 d = p - _Hulls[h].xy, f = _HullWays[h].xy;
                    float s = abs(dot(d, f)) / _Hulls[h].w;
                    float across = abs(d.x * f.y - d.y * f.x);
                    if (s < 0.98 && across < 0.74 * pow(1 - pow(s, 2.4), 0.75) && i.world.y < _Hulls[h].z + 0.75) discard;
                }
                float3 eye = GetCameraPositionWS() - i.world;
                float dist = length(eye);
                float3 v = eye / dist;
                float3 moon = normalize(_Moon.xyz);

                float2 slope = i.wave.xy
                    + Ripple(p / 13 + float2(0.011, -0.043) * t) * 0.16
                    + Ripple(float2(p.y, -p.x) / 5.3 + float2(-0.05, -0.09) * t) * 0.13
                    + Ripple(p / 1.9 + float2(0.09, -0.17) * t) * 0.09 * saturate(1 - dist / 45);
                // Rings spreading from whoever is in the water.
                float2 from = p - _Swimmer.xy;
                float near = max(length(from), 0.001);
                slope += from / near * cos(near * 17 - t * 9) * exp(-near * 1.3) * _Swimmer.w * 0.16;
                float3 n = normalize(float3(-slope.x, 1, -slope.y));
                if (dot(n, v) < 0.02) n = normalize(n + v * (0.02 - dot(n, v)));

                float3 r = reflect(-v, n);
                r.y = abs(r.y);
                float fresnel = 0.02 + 0.98 * pow(1 - saturate(dot(n, v)), 5);
                float3 sky = NightSkyColour(r, moon);

                // The moon's road: sharp glints close by, a broad shimmer further out.
                float rough = lerp(900, 120, saturate(dist / 120));
                float glint = pow(saturate(dot(r, moon)), rough) * 9 + pow(saturate(dot(r, moon)), 60) * 0.16;
                // Long streaks under the lamps offshore.
                float3 streak = 0;
                for (int k = 0; k < 4; k++)
                {
                    float3 l = normalize(_Lamps[k].xyz - i.world);
                    float3 d = r - l;
                    d.y *= 0.22;
                    streak += exp(-dot(d, d) * 900) * float3(1.6, 0.9, 0.35) * step(0.5, _Lamps[k].w);
                }

                float floorY = i.world.z < 26 ? -max(0, i.world.z - 8) * 0.1222 : -2.2;
                float depth = max(0, i.world.y - floorY);
                float3 body = lerp(float3(0.014, 0.038, 0.04), float3(0.0025, 0.016, 0.028), saturate(depth / 1.6));
                // Moonlight coming through the thin top of a wave.
                body += float3(0.0, 0.035, 0.035) * saturate(slope.y * 2.5) * saturate(i.wave.z + 0.25);

                float3 col = lerp(body, sky, fresnel) + (glint * float3(0.62, 0.74, 1) + streak) * saturate(fresnel * 3 + 0.25);

                // Foam: lacy, torn by the water moving under it.
                float2 drift = Ripple(p / 7 + t * 0.02) * 0.05;
                float lace = SAMPLE_TEXTURE2D(_Foam, sampler_Foam, p / 3.1 + drift + float2(0, -0.05) * t).r;
                float fine = SAMPLE_TEXTURE2D(_Foam, sampler_Foam, p.yx / 1.3 - drift).r;
                float tex = saturate(lace * 0.75 + fine * 0.45);
                float edge = 1 - smoothstep(0.0, 0.07, depth);                 // the lip of the sheet on the sand
                float wash = (1 - smoothstep(0.0, 0.34, depth)) * (0.35 + 0.65 * i.wave.w);
                float cover = saturate(i.wave.z * 1.25 + wash * 0.85);
                float foam = saturate((tex - (1 - cover)) * 2.6) + edge * (0.45 + 0.55 * tex);
                float lap = near - 0.3 - 0.025 * sin(atan2(from.y, from.x) * 7 + t * 5);
                foam += (1 - smoothstep(0.0, 0.09, abs(lap))) * saturate(_Swimmer.w * 2) * 0.45 * tex;
                foam = saturate(foam);
                float3 white = float3(0.085, 0.11, 0.16) + float3(0.12, 0.15, 0.2) * saturate(dot(n, moon)) + float3(0.07, 0.08, 0.1) * tex;
                col = lerp(col, white, foam);

                // Clear in the shallows so the sand shows; solid further out.
                float a = 1 - exp(-depth * 2.4);
                a = saturate(max(a, max(fresnel * 1.4, foam)));
                a *= smoothstep(0.0, 0.012, depth) * 0.999 + 0.001;

                // Far off it melts into the sky, so there is no hard line at the horizon.
                col = MixFog(col, i.fog);
                float haze = smoothstep(50, 420, dist);
                col = lerp(col, NightSkyColour(normalize(float3(-v.x, 0.004, -v.z)), moon), haze);
                return half4(col, lerp(a, 1, haze));
            }
            ENDHLSL
        }
    }
}

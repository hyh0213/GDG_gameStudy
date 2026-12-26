Shader "DarkMaze/Mermaid Echo"
{
    Properties
    {
        _Tint ("Echo", Color) = (.9, .92, .95, 1)
        _Noise ("Outline noise", Range(0, 1)) = .28
        _Wet ("Trail", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _Dst ("Destination", Float) = 0
        [Toggle] _Depth ("Depth write", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry+15" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off
            Blend One [_Dst]
            ZWrite [_Depth]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Noise;
                float _Wet;
            CBUFFER_END
            float4 _SonarPulses[4], _SonarParams, _SonarPassive, _SonarState;
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half fade : TEXCOORD3;
            };
            Varyings vert(float4 pos : POSITION, float3 normal : NORMAL, float2 uv : TEXCOORD0, half4 color : COLOR)
            {
                Varyings o;
                o.world = TransformObjectToWorld(pos.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(normal);
                o.uv = uv;
                o.fade = color.a;
                return o;
            }
            float hashCell(float2 p)
            {
                float3 h = frac(p.xyx * float3(.1031, .1030, .0973));
                h += dot(h, h.yzx + 33.33);
                return frac((h.x + h.y) * h.z);
            }
            float water(float2 p)
            {
                float2 cell = floor(p);
                float2 w = smoothstep(0, 1, frac(p));
                return lerp(lerp(hashCell(cell), hashCell(cell + float2(1,0)), w.x),
                            lerp(hashCell(cell + float2(0,1)), hashCell(cell + 1), w.x), w.y);
            }
            half4 frag(Varyings i) : SV_Target
            {
                float d = length(i.world.xz - _SonarPassive.xz);
                float echo = _SonarState.y * saturate(1 - d / max(.01, _SonarPassive.w));
                [unroll] for (int k=0; k<4; ++k)
                {
                    float4 p = _SonarPulses[k];
                    float r = distance(i.world, p.xyz);
                    float age = _SonarState.z - p.w - r / max(.01, _SonarParams.x);
                    if (p.w < 0 || age < 0) continue;
                    float wave = saturate(1 - age / max(.01, _SonarParams.z));
                    echo = max(echo, wave * wave * saturate((_SonarParams.y - r) / 1.5));
                }
                echo *= _SonarState.x;
                float3 tint = _Tint.rgb;
                float light;
                if (_Wet > .5)
                {
                    float v = i.uv.y * 2 - 1;
                    // World-space ripples stay on the floor as the trail grows.
                    float2 p = i.world.xz;
                    float coverage = water(p * 6.5) + .39 * water(p * 21) - .72 * v*v;
                    float pool = smoothstep(.39, .46, coverage);
                    float glint = pool * (1 - smoothstep(.46, .56, coverage));
                    float beads = smoothstep(.78, .9, water(p * 35)) * (1 - pool);
                    light = i.fade * saturate(4 * (1 - abs(v))) * (.2 * pool + .68 * glint + .54 * beads);
                }
                else
                {
                    // Keep face-on surfaces black. Widen the falloff slightly for distant edges.
                    float facing = abs(dot(SafeNormalize(i.normal), GetWorldSpaceNormalizeViewDir(i.world)));
                    float width = clamp(fwidth(facing) * .7, .035, .105);
                    float tick = floor(_SonarState.z * 9);
                    float grain = hashCell(floor(i.pos.xy * .65) + tick * float2(17, 31));
                    float band = hashCell(float2(floor(i.pos.y * .5), tick));
                    float staticNoise = .7 * grain + .3 * band;
                    float edge = .255 + width * .65 + (staticNoise - .5) * .24 * _Noise;
                    float outline = 1 - smoothstep(edge - width, edge + width, facing);
                    light = outline * (1 - _Noise * (1 - staticNoise));

                    // Only short runs of the contour pick up red/blue signal separation.
                    float burst = hashCell(floor(i.pos.xy / float2(8, 2)) + tick * float2(9, 7));
                    float strength = smoothstep(.7, .93, burst) * saturate(_Noise * 3.2);
                    float side = smoothstep(.36, .64, .65 * band + .35 * grain);
                    float3 fringe = lerp(float3(1, .06, .035), float3(.035, .22, 1), side);
                    tint = lerp(tint, fringe, strength);
                }
                return half4(tint * light * echo, 1);
            }
            ENDHLSL
        }
    }
}

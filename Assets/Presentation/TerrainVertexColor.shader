// Terrain shader: per-vertex color (surface palette baked into the mesh) + directional light,
// with subtle PROCEDURAL world-scaled texture detail (grain / grass tufts / stone / sand /
// ripple) layered on top of the baked surface tone. No displacement, no transparency, no
// expensive loops — a handful of cheap hash/sin calls per pixel.
//
// Robustness contract (see TerrainView.BuildMesh / TerrainView.SurfaceColor):
//  * The mesh always bakes a surface/height color stream. A mesh with NO color stream reaches
//    the vertex stage as flat white (Unity's substitute), which previously lit to a washed-out
//    GRAY ground. The frag stage therefore detects the "all white" sentinel and substitutes
//    _FallbackColor so a map can never render as an untextured gray battlefield.
//  * The pass is explicitly opaque: RenderType=Opaque, Queue=Geometry, ZWrite On, Cull Back.
//    Output alpha is always 1.0, so the battlefield is never transparent.
Shader "AncientWarfare/TerrainVertexColor"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        // Defensive surface tone used only when the mesh color stream is absent (white sentinel).
        // Grass olive, matching the catalog default; documented so a gray map is never shipped.
        _FallbackColor ("Fallback Surface", Color) = (0.36, 0.42, 0.22, 1)
        _DetailStrength ("Detail Strength", Range(0, 1)) = 0.86
        _GroundDetail ("Ground Detail", Float) = 1
        _AirColor ("Haze Color", Color) = (0.71,0.72,0.71,1)
        _HazeStrength ("Haze Strength", Float) = 0.20
        _WorldScale ("Detail World Scale", Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 100

        Pass
        {
            Tags { "LightMode"="ForwardBase" }

            Cull Back
            ZWrite On
            ZTest LEqual

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 color : COLOR;
                float4 layers : TEXCOORD1;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldNormal : TEXCOORD0;
                float4 color : TEXCOORD1;
                float3 worldPos : TEXCOORD2;
                float4 layers : TEXCOORD3;
                SHADOW_COORDS(4)
            };

            float4 _Color;
            float4 _FallbackColor;
            float _DetailStrength;
            float _WorldScale;
            float _GroundDetail;
            float4 _AirColor;
            float _HazeStrength;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.color = v.color * _Color;
                o.layers = v.layers * _GroundDetail;
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                TRANSFER_SHADOW(o);
                return o;
            }

            // Cheap value-noise-ish hash for procedural grain (two calls, no loops).
            float Hash12 (float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            // Interpolation avoids visible square boundaries between noise cells.
            float ValueNoise (float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f); // smoothstep

                float a = Hash12(i);
                float b = Hash12(i + float2(1.0, 0.0));
                float c = Hash12(i + float2(0.0, 1.0));
                float d = Hash12(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.worldNormal);

                // Missing COLOR stream arrives as white. No authored surface tone is near white
                // (brightest is Sand ~0.62 + tint), so a >=0.999 test cleanly marks "uncolored".
                float3 vc = i.color.rgb;
                float uncolored = step(0.9995, min(vc.r, min(vc.g, vc.b)));
                float3 surface = lerp(saturate(vc), _FallbackColor.rgb, uncolored);

                // ---- procedural detail, world-scaled, multi-octave so large fields read as
                //      natural ground instead of flat paint ----
                float2 wp = i.worldPos.xz * _WorldScale;

                float broad = ValueNoise(wp * 0.58);
                float mid = ValueNoise(wp * 1.95 + 7.1);
                float coarse = ValueNoise(wp * 4.2 + 19.0);
                float fine = ValueNoise(wp * 11.5);
                float micro = ValueNoise(wp * 28.0 + 3.3);
                // Finite-difference micro-bump gradient for tactile relief on ground & masonry
                float eps = 0.14;
                float hC = ValueNoise(wp * 9.5 + 4.2);
                float hX = ValueNoise((wp + float2(eps, 0.0)) * 9.5 + 4.2);
                float hZ = ValueNoise((wp + float2(0.0, eps)) * 9.5 + 4.2);

                float water = i.layers.x;
                water = saturate(water + ((coarse - 0.5) * 0.21 + (broad - 0.5) * 0.17)
                    * water * (1.0 - water) * 4.0);
                float road = i.layers.y;
                float sand = i.layers.z;
                float slope = 1.0 - saturate(n.y);
                float rock = saturate(i.layers.w + 0.94 * smoothstep(0.11, 0.44, slope)) * _GroundDetail;
                float vegetation = saturate(1.0 - water - road - sand - rock) * _GroundDetail;
                float sceneryMask = 1.0 - _GroundDetail;

                // Perturb surface normal with procedural micro-relief (stronger on rock/cobbles/scenery)
                float bumpAmp = lerp(0.18, 0.34, saturate(rock + road * 0.7 + sceneryMask * 0.6)) * (1.0 - water);
                float3 nBump = normalize(n + float3((hC - hX) * bumpAmp * 4.5, 0.0, (hC - hZ) * bumpAmp * 4.5));

                // Multi-scale soil, meadow, rock strata, dune ripples and cobblestone roads.
                float3 det = (broad - 0.5) * 0.15 + (mid - 0.5) * 0.09 + (fine - 0.5) * 0.08 + (micro - 0.5) * 0.04;
                float dry = smoothstep(0.32, 0.78, broad * 0.68 + coarse * 0.32);
                det += vegetation * (dry - 0.35) * float3(0.17, 0.11, 0.015);
                // Stratified rock cliffs with subtle moss on gentler crevices
                float sandstone = sin(i.worldPos.y * 10.5 + coarse * 4.8 + wp.x * 1.6) * 0.5 + 0.5;
                float moss = smoothstep(0.55, 0.85, n.y) * smoothstep(0.45, 0.78, mid) * 0.12;
                det += rock * ((sandstone - 0.5) * float3(0.18, 0.13, 0.09) + (micro - 0.5) * 0.07
                    + moss * float3(-0.06, 0.09, -0.05));
                // Wind-rippled desert dunes
                float ripple = sin(wp.x * 12.5 + wp.y * 6.5 + broad * 7.5) * 0.5 + 0.5;
                det += sand * ((ripple - 0.5) * 0.075 + (coarse - 0.5) * 0.10 + (micro - 0.5) * 0.05);
                // Roman cobblestone / flagstone paving on roads with recessed mortar
                float2 cobbleUv = wp * 5.6;
                float cobbleX = smoothstep(0.07, 0.20, abs(frac(cobbleUv.x + floor(cobbleUv.y) * 0.37) - 0.5));
                float cobbleY = smoothstep(0.07, 0.20, abs(frac(cobbleUv.y) - 0.5));
                float cobble = cobbleX * cobbleY;
                float cobbleTone = ValueNoise(floor(cobbleUv) * 1.37) - 0.5;
                det += road * ((cobble - 0.62) * 0.18 + cobbleTone * 0.09 + (fine - 0.5) * 0.07);
                // Grass reads as lush directional blades + clover/wildflower + damp dark soil crevices
                float blades = ValueNoise(wp * float2(24.0, 38.0));
                float lush = smoothstep(0.26, 0.76, ValueNoise(wp * 0.22 + 7.3));
                float wildflower = smoothstep(0.86, 0.97, micro) * lush * 0.09;
                float soilCrevice = (1.0 - smoothstep(0.20, 0.55, fine)) * 0.055;
                det += vegetation * ((blades - 0.5) * 0.095 + (coarse - 0.5) * 0.06
                    + (lush - 0.5) * float3(-0.05, 0.055, -0.025)
                    + wildflower * float3(0.22, 0.17, 0.04) - soilCrevice);
                // Scenery procedural grain (masonry courses, bark streaks, dappled leaf variation)
                float verticalGrain = ValueNoise(float2(i.worldPos.x * 3.8 + i.worldPos.z * 3.8, i.worldPos.y * 7.5));
                float masonry = sin(i.worldPos.y * 14.0 + coarse * 1.6) * 0.5 + 0.5;
                det += sceneryMask * ((verticalGrain - 0.5) * 0.14 + (masonry - 0.5) * 0.07 + (micro - 0.5) * 0.05);

                float3 rockTone = float3(0.40, 0.36, 0.30) + (coarse - 0.5) * 0.16;
                surface = lerp(surface, rockTone, rock * (1.0 - water) * 0.70);
                // Wet shoreline soil darkening along water edges
                float wetBank = smoothstep(0.02, 0.28, water) * (1.0 - smoothstep(0.28, 0.70, water));
                surface *= (1.0 - wetBank * 0.22);

                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                float3 viewDir = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);
                float ndl = saturate(dot(nBump, lightDir));
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                // Cool sky-tinted ambient in shadows vs warm directional sun for natural grounded contrast
                float ao = lerp(1.0, i.color.a, _GroundDetail) * (0.82 + 0.18 * saturate(n.y));
                float3 skyAmb = lerp(float3(0.34, 0.33, 0.30), float3(0.47, 0.49, 0.52), nBump.y * 0.5 + 0.5);
                float shadowTerm = lerp(0.32, 1.0, atten);
                float3 shadowTint = lerp(float3(0.84, 0.89, 0.98), float3(1.0, 1.0, 1.0), atten);
                float3 halfDir = normalize(lightDir + viewDir);
                float microSpec = pow(saturate(dot(nBump, halfDir)), 20.0)
                    * (0.04 + rock * 0.08 + road * 0.06 + wetBank * 0.18) * atten;
                float3 lit = saturate(surface + det * _DetailStrength)
                    * (skyAmb * ao * shadowTint + ndl * shadowTerm * _LightColor0.rgb * 1.12 * ao)
                    + microSpec * _LightColor0.rgb;

                // Layered travelling ripples and sky reflection make rivers and the coast read as water.
                if (water > 0.01)
                {
                    float bend = ValueNoise(wp * 1.3 + float2(_Time.y * 0.17, 11.3));
                    float waveX = sin(wp.x * 7.0 + wp.y * 12.0 - _Time.y * 1.7 + bend * 11.5);
                    float waveZ = sin(wp.x * 15.0 + wp.y * 17.0 + _Time.y * 2.1 + broad * 18.0);
                    float3 rippleNormal = normalize(float3(waveX * 0.068 + waveZ * 0.02, 1.0, waveZ * 0.045));
                    float3 view = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);
                    float sparkle = pow(saturate(dot(rippleNormal, normalize(view + lightDir))), 38.0);
                    float reflectSky = pow(1.0 - saturate(dot(rippleNormal, view)), 2.0);
                    float shore = smoothstep(0.32, 0.64, water) * (1.0 - smoothstep(0.64, 0.91, water));
                    float3 baseWater = lerp(surface * 1.25, float3(0.23, 0.38, 0.34), sand * 0.72);
                    float3 wet = lerp(baseWater, _AirColor.rgb * 0.72, 0.24 + reflectSky * 0.42);
                    wet += sparkle * (0.09 + 0.18 * bend) + waveX * 0.012 + waveZ * 0.007
                        + shore * (0.024 + 0.068 * fine) * (1.0 - sand);
                    lit = lerp(lit, wet, smoothstep(0.13, 0.84, water));
                }

                // Slow drifting cloud shadows give the field moving light without any extra pass.
                float cloud = ValueNoise(wp * 0.045 + float2(_Time.y * 0.012, _Time.y * 0.008));
                float cloudDetail = ValueNoise(wp * 0.11 - float2(_Time.y * 0.02, 3.7));
                float cloudShade = 1.0 - 0.20 * smoothstep(0.42, 0.78, cloud * 0.7 + cloudDetail * 0.3);
                lit *= cloudShade;

                float haze = smoothstep(40.0, 340.0, distance(_WorldSpaceCameraPos.xyz, i.worldPos));
                lit = lerp(lit, _AirColor.rgb, haze * _HazeStrength);
                return fixed4(lit, 1.0);
            }
            ENDCG
        }
    }
    // Vertex-color-aware fallback; plain "Diffuse" ignores COLOR and would render flat gray.
    FallBack "Legacy Shaders/VertexLit"
}

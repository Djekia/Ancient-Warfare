// Terrain & Scenery shader: per-vertex color + directional light + shadows, with domain-warped
// multi-scale procedural terrain detail (meadows, soil, stone cliffs, dune ripples, Roman
// flagstones, animated reflective water) and material-aware scenery shading (_SceneryStyle)
// so walls get ashlar masonry, timber gets wood grain, foliage gets dappled leaf variation,
// roofs get clay tile ribs, and iron gets a dark metallic sheen.
//
// Robustness contract (see TerrainView.BuildMesh / TerrainView.SurfaceColor):
//  * White sentinel (all channels >= 0.9995) substitutes _FallbackColor.
//  * Explicitly opaque: RenderType=Opaque, Queue=Geometry, ZWrite On, Cull Back.
Shader "AncientWarfare/TerrainVertexColor"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _FallbackColor ("Fallback Surface", Color) = (0.36, 0.42, 0.22, 1)
        _DetailStrength ("Detail Strength", Range(0, 1)) = 0.86
        _GroundDetail ("Ground Detail", Float) = 1
        // 0=Stone masonry, 1=Timber grain, 2=Foliage dapple, 3=Rock strata, 4=Fabric weave,
        // 5=Terracotta tiles, 6=Plaster/Marble, 7=Forged Iron/Metal, 8=Thatch/Earth
        _SceneryStyle ("Scenery Style", Float) = 0
        _AirColor ("Haze Color", Color) = (0.71,0.72,0.71,1)
        _HazeStrength ("Haze Strength", Float) = 0.16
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
            float _SceneryStyle;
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

            float Hash12 (float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float ValueNoise (float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);

                float a = Hash12(i);
                float b = Hash12(i + float2(1.0, 0.0));
                float c = Hash12(i + float2(0.0, 1.0));
                float d = Hash12(i + float2(1.0, 1.0));

                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.worldNormal);

                float3 vc = i.color.rgb;
                float uncolored = step(0.9995, min(vc.r, min(vc.g, vc.b)));
                float3 surface = lerp(saturate(vc), _FallbackColor.rgb, uncolored);

                // Domain-warped world coordinates eliminate repetitive mottled "cow-spot" noise.
                float2 wp = i.worldPos.xz * _WorldScale;
                float warpX = ValueNoise(wp * 0.09 + 11.4) - 0.5;
                float warpZ = ValueNoise(wp * 0.09 + 47.2) - 0.5;
                float2 wpw = wp + float2(warpX, warpZ) * 4.5;

                float macro = ValueNoise(wpw * 0.14 + 3.1);
                float broad = ValueNoise(wpw * 0.42 + 13.7);
                float mid = ValueNoise(wpw * 1.65 + 7.1);
                float coarse = ValueNoise(wp * 3.8 + 19.0);
                float fine = ValueNoise(wp * 11.5);
                float micro = ValueNoise(wp * 27.0 + 3.3);

                // Finite-difference micro-bump gradient for tactile relief.
                float eps = 0.13;
                float hC = ValueNoise(wp * 9.5 + 4.2);
                float hX = ValueNoise((wp + float2(eps, 0.0)) * 9.5 + 4.2);
                float hZ = ValueNoise((wp + float2(0.0, eps)) * 9.5 + 4.2);

                float water = i.layers.x;
                water = saturate(water + ((coarse - 0.5) * 0.18 + (broad - 0.5) * 0.14)
                    * water * (1.0 - water) * 3.8);
                float road = i.layers.y;
                float sand = i.layers.z;
                float slope = 1.0 - saturate(n.y);
                float rock = saturate(i.layers.w + 0.92 * smoothstep(0.12, 0.44, slope)) * _GroundDetail;
                float vegetation = saturate(1.0 - water - road - sand - rock) * _GroundDetail;
                float sceneryMask = 1.0 - _GroundDetail;

                float style = _SceneryStyle;
                float isMetal = sceneryMask * step(6.5, style) * step(style, 7.5);
                float isFoliage = sceneryMask * step(1.5, style) * step(style, 2.5);
                float isStone = sceneryMask * (step(style, 0.5) + step(2.5, style) * step(style, 3.5));
                float isTimber = sceneryMask * step(0.5, style) * step(style, 1.5);
                float isFabric = sceneryMask * step(3.5, style) * step(style, 4.5);
                float isTile = sceneryMask * step(4.5, style) * step(style, 5.5);
                float isPlaster = sceneryMask * step(5.5, style) * step(style, 6.5);
                float isThatch = sceneryMask * step(7.5, style);

                float bumpAmp = lerp(0.15, 0.30, saturate(rock + road * 0.75 + isStone * 0.65 + isTile * 0.5))
                    * (1.0 - water) * (1.0 - isFoliage * 0.65) * (1.0 - isPlaster * 0.5);
                float3 nBump = normalize(n + float3((hC - hX) * bumpAmp * 4.2, 0.0, (hC - hZ) * bumpAmp * 4.2));

                // ---- Ground procedural detail ----
                float3 det = _GroundDetail * ((macro - 0.5) * 0.11 + (broad - 0.5) * 0.09
                    + (mid - 0.5) * 0.075 + (fine - 0.5) * 0.065 + (micro - 0.5) * 0.035);

                // Warm Mediterranean dry-grass patches + directional grass blades + wildflower specks.
                float dry = smoothstep(0.35, 0.76, macro * 0.62 + broad * 0.38);
                float blades = ValueNoise(wp * float2(24.0, 38.0));
                float lush = smoothstep(0.28, 0.74, macro * 0.5 + ValueNoise(wpw * 0.25 + 7.3) * 0.5);
                float wildflower = smoothstep(0.88, 0.97, micro) * lush * 0.07;
                float soilCrevice = (1.0 - smoothstep(0.20, 0.55, fine)) * 0.048;
                det += vegetation * ((dry - 0.42) * float3(0.13, 0.085, 0.01)
                    + (blades - 0.5) * 0.085 + (coarse - 0.5) * 0.045
                    + (lush - 0.5) * float3(-0.04, 0.048, -0.02)
                    + wildflower * float3(0.20, 0.16, 0.04) - soilCrevice);

                // Stratified rock cliffs with subtle alpine lichen/moss on ledges.
                float sandstone = sin(i.worldPos.y * 9.5 + coarse * 4.5 + wpw.x * 1.4) * 0.5 + 0.5;
                float moss = smoothstep(0.58, 0.86, n.y) * smoothstep(0.45, 0.78, mid) * 0.11;
                det += rock * ((sandstone - 0.5) * float3(0.17, 0.125, 0.085) + (micro - 0.5) * 0.065
                    + moss * float3(-0.055, 0.08, -0.045));

                // Wind-rippled desert dunes.
                float ripple = sin(wpw.x * 11.0 + wpw.y * 5.8 + broad * 6.5) * 0.5 + 0.5;
                det += sand * ((ripple - 0.5) * 0.07 + (coarse - 0.5) * 0.085 + (micro - 0.5) * 0.045);

                // Roman polygonal basalt/flagstone cobbles with recessed mortar & subtle wheel tracks.
                float2 cobbleUv = wp * 5.2;
                float rowId = floor(cobbleUv.y);
                float cobbleX = smoothstep(0.06, 0.18, abs(frac(cobbleUv.x + rowId * 0.41) - 0.5));
                float cobbleY = smoothstep(0.06, 0.18, abs(frac(cobbleUv.y) - 0.5));
                float cobble = cobbleX * cobbleY;
                float cobbleTone = ValueNoise(float2(floor(cobbleUv.x + rowId * 0.41), rowId) * 1.73) - 0.5;
                det += road * ((cobble - 0.62) * 0.17 + cobbleTone * 0.10 + (fine - 0.5) * 0.06);

                // ---- Material-specific scenery procedural detail ----
                float uAlong = i.worldPos.x + i.worldPos.z;
                // Stone / Rock: coursed ashlar block joints + weathering + lower dirt grime.
                float courseY = frac(i.worldPos.y * 1.35);
                float courseIdx = floor(i.worldPos.y * 1.35);
                float blockX = frac(uAlong * 0.72 + courseIdx * 0.47);
                float mortar = smoothstep(0.04, 0.11, courseY) * smoothstep(0.04, 0.11, blockX);
                float stoneBlockTone = ValueNoise(float2(floor(uAlong * 0.72 + courseIdx * 0.47), courseIdx)) - 0.5;
                float baseGrime = (1.0 - smoothstep(0.0, 1.8, i.worldPos.y)) * 0.07;
                det += isStone * ((mortar - 0.80) * 0.14 + stoneBlockTone * 0.09 + (fine - 0.5) * 0.055 - baseGrime);

                // Timber: vertical wood-plank grain & knots.
                float woodGrain = ValueNoise(float2(uAlong * 6.5, i.worldPos.y * 1.4));
                float plankSeam = smoothstep(0.05, 0.14, abs(frac(uAlong * 2.2) - 0.5));
                det += isTimber * ((woodGrain - 0.5) * 0.14 + (plankSeam - 0.7) * 0.07 + (micro - 0.5) * 0.04);

                // Foliage: soft organic dappled sunlight (NO horizontal stone bands!).
                float leafDapple = ValueNoise(i.worldPos.xz * 2.4 + i.worldPos.y * 1.7);
                float leafFine = ValueNoise(i.worldPos.xz * 7.8 - i.worldPos.y * 3.1);
                det += isFoliage * ((leafDapple - 0.5) * 0.16 + (leafFine - 0.5) * 0.09
                    + float3(-0.02, 0.04, -0.02) * saturate(n.y));

                // Fabric (tents & banners): soft cloth weave + subtle vertical folds.
                float folds = sin(uAlong * 4.5 + i.worldPos.y * 1.2) * 0.5 + 0.5;
                det += isFabric * ((folds - 0.5) * 0.08 + (fine - 0.5) * 0.05);

                // Terracotta roof tiles: overlapping Roman imbrex/tegula ribs.
                float tileRib = sin(uAlong * 16.0) * 0.5 + 0.5;
                float tileCourse = frac(i.worldPos.y * 3.2);
                det += isTile * ((tileRib - 0.5) * 0.11 + (tileCourse - 0.5) * 0.06 + (coarse - 0.5) * 0.08);

                // Plaster / Marble: subtle sunlit stucco warmth & smooth veining.
                float stucco = ValueNoise(float2(uAlong * 1.4, i.worldPos.y * 1.6));
                det += isPlaster * ((stucco - 0.5) * 0.09 + (fine - 0.5) * 0.04 - baseGrime * 0.8);

                // Forged Iron: hammered dark metal grain.
                det += isMetal * ((fine - 0.5) * 0.08 + (micro - 0.5) * 0.05);

                // Thatch / Earth: straw streaks.
                float straw = ValueNoise(float2(uAlong * 9.0, i.worldPos.y * 2.5));
                det += isThatch * ((straw - 0.5) * 0.15 + (micro - 0.5) * 0.06);

                float3 rockTone = float3(0.41, 0.37, 0.31) + (coarse - 0.5) * 0.14;
                surface = lerp(surface, rockTone, rock * (1.0 - water) * 0.68);
                // Wet shoreline soil darkening along water edges.
                float wetBank = smoothstep(0.02, 0.28, water) * (1.0 - smoothstep(0.28, 0.72, water));
                surface *= (1.0 - wetBank * 0.24);

                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                float3 viewDir = normalize(_WorldSpaceCameraPos.xyz - i.worldPos);
                float ndl = saturate(dot(nBump, lightDir));
                // Subtle wrap lighting on foliage so canopies look lush instead of harsh dark spheres.
                ndl = lerp(ndl, saturate(dot(n, lightDir) * 0.65 + 0.35), isFoliage * 0.55);
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);

                float ao = lerp(1.0, i.color.a, _GroundDetail) * (0.80 + 0.20 * saturate(n.y));
                float3 skyAmb = lerp(float3(0.32, 0.30, 0.27), float3(0.46, 0.48, 0.52), nBump.y * 0.5 + 0.5);
                float shadowTerm = lerp(0.30, 1.0, atten);
                float3 shadowTint = lerp(float3(0.82, 0.87, 0.97), float3(1.0, 1.0, 1.0), atten);
                float3 halfDir = normalize(lightDir + viewDir);
                float specPower = lerp(20.0, 48.0, isMetal);
                float specAmt = 0.04 + rock * 0.07 + road * 0.07 + wetBank * 0.20 + isMetal * 0.38 + isPlaster * 0.06;
                float microSpec = pow(saturate(dot(nBump, halfDir)), specPower) * specAmt * atten;

                float3 lit = saturate(surface + det * _DetailStrength)
                    * (skyAmb * ao * shadowTint + ndl * shadowTerm * _LightColor0.rgb * 1.15 * ao)
                    + microSpec * _LightColor0.rgb;

                // Animated reflective water with dual ripples, Fresnel sky reflection & shore foam.
                if (water > 0.01)
                {
                    float bend = ValueNoise(wp * 1.2 + float2(_Time.y * 0.16, 11.3));
                    float waveX = sin(wp.x * 6.5 + wp.y * 11.5 - _Time.y * 1.6 + bend * 10.5);
                    float waveZ = sin(wp.x * 14.5 + wp.y * 16.0 + _Time.y * 2.0 + broad * 16.0);
                    float3 rippleNormal = normalize(float3(waveX * 0.062 + waveZ * 0.022, 1.0, waveZ * 0.044));
                    float sparkle = pow(saturate(dot(rippleNormal, normalize(viewDir + lightDir))), 44.0);
                    float reflectSky = pow(1.0 - saturate(dot(rippleNormal, viewDir)), 2.2);
                    float shore = smoothstep(0.28, 0.60, water) * (1.0 - smoothstep(0.60, 0.88, water));
                    float3 baseWater = lerp(surface * 1.18, float3(0.18, 0.35, 0.33), sand * 0.70);
                    float3 wet = lerp(baseWater, _AirColor.rgb * 0.78, 0.22 + reflectSky * 0.48);
                    wet += sparkle * _LightColor0.rgb * (0.14 + 0.22 * bend) + waveX * 0.012 + waveZ * 0.007
                        + shore * (0.04 + 0.08 * fine) * (1.0 - sand * 0.5);
                    lit = lerp(lit, wet, smoothstep(0.12, 0.80, water));
                }

                // Slow drifting cloud shadows across open terrain & cities.
                float cloud = ValueNoise(wp * 0.042 + float2(_Time.y * 0.011, _Time.y * 0.007));
                float cloudDetail = ValueNoise(wp * 0.10 - float2(_Time.y * 0.018, 3.7));
                float cloudShade = 1.0 - 0.18 * smoothstep(0.44, 0.78, cloud * 0.7 + cloudDetail * 0.3);
                lit *= cloudShade;

                // Distance atmospheric perspective keeps the playable battlefield (|x|,|z| <= 200)
                // crisp while keeping horizon mist low along the outer foothills so more sky reads.
                float camDist = distance(_WorldSpaceCameraPos.xyz, i.worldPos);
                float edgeDist = max(abs(i.worldPos.x), abs(i.worldPos.z));
                float nearHaze = smoothstep(125.0, 580.0, camDist) * _HazeStrength;
                float lowFogFactor = saturate(1.0 - max(0.0, i.worldPos.y - 8.0) * 0.014);
                float borderMist = smoothstep(215.0, 680.0, edgeDist);
                borderMist = saturate(pow(borderMist, 1.25) * lerp(0.78, 1.04, lowFogFactor));
                float farCamMist = smoothstep(420.0, 1300.0, camDist) * 0.86 * lerp(0.80, 1.0, lowFogFactor);
                float mist = saturate(max(nearHaze, max(borderMist, farCamMist)));
                // Cool Rayleigh aerial desaturation across mid-distant hills before full mist.
                float lum = dot(lit, float3(0.299, 0.587, 0.114));
                float3 aerial = lerp(lit, lerp(float3(lum, lum, lum), _AirColor.rgb, 0.58), mist * 0.45);
                lit = lerp(aerial, _AirColor.rgb, mist);
                return fixed4(lit, 1.0);
            }
            ENDCG
        }
    }
    FallBack "Legacy Shaders/VertexLit"
}

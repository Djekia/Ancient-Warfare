// GPU-instanced soldier shader: one draw call per 1023 soldiers, per-instance color and
// per-instance atlas window. Simple directional + constant ambient (no light-probe dependency)
// so instanced batches stay cheap at 436+ soldiers. _Color and _TexST are instanced properties
// fed via MaterialPropertyBlock; _MainTex is the shared procedural faction/class atlas.
// The shader stays usable without the atlas: when _TexST is the whole texture and _MainTex is
// white, the result is the original flat-colour look.
Shader "AncientWarfare/InstancedSoldier"
{
    Properties
    {
        _MainTex ("Atlas", 2D) = "white" {}
        [HideInInspector] _VertexPalette ("Vertex Palette", Float) = 0
        _Color ("Color", Color) = (1,1,1,1)
        [HideInInspector] _TexST ("Atlas Window", Vector) = (0,0,1,1)
        [HideInInspector] _TeamTint ("Team Tint", Vector) = (1,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 100

        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            // Baked rigs keep thin shells (shields, cloth, straps) and decimation leaves a few
            // inward faces; culling those shows holes, so render both sides and light them alike.
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            sampler2D _MainTex;
            float _VertexPalette;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float4 palette : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldNormal : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float4 palette : TEXCOORD2;
                float3 worldPos : TEXCOORD3;
                float localY : TEXCOORD5;
                SHADOW_COORDS(4)
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Color)
                UNITY_DEFINE_INSTANCED_PROP(float4, _TexST)
                UNITY_DEFINE_INSTANCED_PROP(float4, _TeamTint)
            UNITY_INSTANCING_BUFFER_END(Props)

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldNormal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.localY = v.vertex.y;
                float4 st = UNITY_ACCESS_INSTANCED_PROP(Props, _TexST);
                o.palette = v.palette;
                o.uv = v.uv * st.zw + st.xy;
                TRANSFER_SHADOW(o);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float4 col = UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
                float tint = UNITY_ACCESS_INSTANCED_PROP(Props, _TeamTint).x;
                float4 tex = tex2D(_MainTex, i.uv);
                float3 albedo = lerp(tex.rgb, col.rgb, tint);
                if (_VertexPalette > 1.5)
                    albedo = tex.rgb;
                else if (_VertexPalette > 0.5)
                    albedo = lerp(i.palette.rgb, col.rgb * 0.68, i.palette.a * 0.55);
                float3 n = normalize(i.worldNormal);
                float3 viewDir = normalize(_WorldSpaceCameraPos - i.worldPos);
                if (dot(n, viewDir) < 0.0) n = -n;
                float3 lightDir = normalize(_WorldSpaceLightPos0.xyz);
                // Soft wrap diffuse keeps faces/cloth natural while preserving crisp sun side
                float ndl = saturate(dot(n, lightDir));
                float wrap = saturate((dot(n, lightDir) + 0.18) / 1.18);
                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);
                // Subtle grounded foot AO anchors boots naturally into the ground shadow
                float footAo = lerp(0.76, 1.0, smoothstep(0.0, 0.42, i.localY));
                float shadow = lerp(0.36, 1.0, atten);
                float3 shadowTint = lerp(float3(0.84, 0.89, 0.98), float3(1.0, 1.0, 1.0), atten);
                // Warm earth bounce from below, cool sky fill from above
                float3 ambient = lerp(float3(0.30, 0.27, 0.22), float3(0.48, 0.50, 0.54), n.y * 0.5 + 0.5) * footAo * shadowTint;
                float3 halfDir = normalize(lightDir + viewDir);
                float metalMask = _VertexPalette > 0.5 ? saturate(1.0 - i.palette.a) : 0.25;
                float specPower = lerp(18.0, 42.0, metalMask);
                float specStrength = lerp(0.07, 0.52, metalMask);
                float spec = pow(saturate(dot(n, halfDir)), specPower) * specStrength * atten;
                float fresnel = pow(1.0 - saturate(dot(n, viewDir)), 3.2);
                float rim = fresnel * lerp(0.10, 0.24, metalMask) * footAo;
                float3 lit = albedo * (ambient + lerp(ndl, wrap, 0.25) * shadow * _LightColor0.rgb * 1.08 * footAo)
                    + (spec + rim) * _LightColor0.rgb;
                return fixed4(lit, col.a * tex.a);
            }
            ENDCG
        }

        // GPU-instanced directional shadow caster so soldiers cast real dynamic shadows.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            Cull Off

            CGPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            struct appdataShadow
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2fShadow
            {
                V2F_SHADOW_CASTER;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2fShadow vertShadow(appdataShadow v)
            {
                v2fShadow o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }

            float4 fragShadow(v2fShadow i) : SV_Target
            {
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
    FallBack "Diffuse"
}

// Reusable toon shader for props / environment (Built-in Render Pipeline).
Shader "Toon/ToonStyle_BuiltIn"
{
    Properties
    {
        _MainTex ("Base Texture", 2D) = "white" {}
        _Color ("Base Tint", Color) = (1, 1, 1, 1)

        [Header(Color Adjust)]
        _Saturation ("Saturation", Float) = 1.25
        _Value ("Value", Float) = 1.08

        [Header(Toon Bands)]
        _Band0 ("Shadow Band", Color) = (0.810, 0.748, 0.896, 1)
        _Band1 ("Mid Band", Color) = (0.955, 0.936, 0.978, 1)
        _Band2 ("Lit Band", Color) = (1, 1, 1, 1)
        _Threshold1 ("Shadow -> Mid threshold", Range(0,1)) = 0.105
        _Threshold2 ("Mid -> Lit threshold", Range(0,1)) = 0.587
        _LightStrength ("Light Strength", Float) = 3
        _Albedo ("Light Catcher Albedo", Float) = 0.8
        _Ambient ("Ambient Added To Lighting", Range(0,1)) = 0

        [Header(Rim)]
        _RimColor ("Rim Tint", Color) = (1, 0.767, 0.854, 1)
        _RimBlend ("Rim Blend", Range(0,1)) = 0.35
        _RimThreshold ("Rim Threshold", Range(0,1)) = 0.62
        _RimStrength ("Rim Strength (0 = off)", Range(0,1)) = 0.5

        [Header(Outline)]
        [Toggle] _OutlineOn ("Outline On", Float) = 1
        _OutlineColor ("Outline Color", Color) = (0, 0, 0, 1)
        _OutlineWidth ("Outline Width (world units)", Float) = 0.0044

        [Header(Surface)]
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull (Off = two-sided, for leaves)", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }

        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull [_Cull]

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            sampler2D _MainTex; float4 _MainTex_ST;
            float4 _Color;
            float _Saturation, _Value;
            float4 _Band0, _Band1, _Band2;
            float _Threshold1, _Threshold2, _LightStrength, _Albedo, _Ambient;
            float4 _RimColor;
            float _RimBlend, _RimThreshold, _RimStrength;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 posWS : TEXCOORD2;
                SHADOW_COORDS(3)
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
                o.normalWS = UnityObjectToWorldNormal(v.normal);
                o.posWS = mul(unity_ObjectToWorld, v.vertex).xyz;
                TRANSFER_SHADOW(o)
                return o;
            }

            float3 RGBtoHSV(float3 c)
            {
                float4 K = float4(0.0, -1.0/3.0, 2.0/3.0, -1.0);
                float4 p = lerp(float4(c.bg, K.wz), float4(c.gb, K.xy), step(c.b, c.g));
                float4 q = lerp(float4(p.xyw, c.r), float4(c.r, p.yzx), step(p.x, c.r));
                float d = q.x - min(q.w, q.y);
                float e = 1.0e-10;
                return float3(abs(q.z + (q.w - q.y) / (6.0 * d + e)), d / (q.x + e), q.x);
            }
            float3 HSVtoRGB(float3 c)
            {
                float4 K = float4(1.0, 2.0/3.0, 1.0/3.0, 3.0);
                float3 p = abs(frac(c.xxx + K.xyz) * 6.0 - K.www);
                return c.z * lerp(K.xxx, saturate(p - K.xxx), c.y);
            }
            float FresnelDielectricCos(float cosi, float eta)
            {
                float c = abs(cosi);
                float g = eta * eta - 1.0 + c * c;
                if (g > 0.0)
                {
                    g = sqrt(g);
                    float A = (g - c) / (g + c);
                    float B = (c * (g + c) - 1.0) / (c * (g - c) + 1.0);
                    return 0.5 * A * A * (1.0 + B * B);
                }
                return 1.0;
            }

            fixed4 frag(v2f i, fixed facing : VFACE) : SV_Target
            {
                float3 N = normalize(i.normalWS) * (facing > 0 ? 1 : -1);
                float3 V = normalize(_WorldSpaceCameraPos - i.posWS);
                float3 L = normalize(_WorldSpaceLightPos0.xyz);

                float3 tex = tex2D(_MainTex, i.uv).rgb * _Color.rgb;
                float3 hsv = RGBtoHSV(tex);
                hsv.y = saturate(hsv.y * _Saturation);
                hsv.z = hsv.z * _Value;
                float3 baseCol = HSVtoRGB(hsv);

                float atten = SHADOW_ATTENUATION(i);
                float ndl = saturate(dot(N, L));
                float3 lit = _Albedo * (_LightColor0.rgb * _LightStrength * ndl * atten + _Ambient);
                float lum = dot(lit, float3(0.2126, 0.7152, 0.0722));

                float3 band = _Band0.rgb;
                band = lum >= _Threshold1 ? _Band1.rgb : band;
                band = lum >= _Threshold2 ? _Band2.rgb : band;
                float3 col = baseCol * band;

                float eta = max(1.0 - _RimBlend, 1e-5);
                float fres = FresnelDielectricCos(dot(N, V), eta);
                float rimBand = fres >= _RimThreshold ? 1.0 : 0.0;
                col += _RimColor.rgb * (rimBand * _RimStrength);

                return fixed4(col, 1);
            }
            ENDCG
        }

        Pass
        {
            Cull Front

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float _OutlineOn;
            float4 _OutlineColor;
            float _OutlineWidth;

            struct v2f { float4 pos : SV_POSITION; };

            v2f vert(appdata_base v)
            {
                v2f o;
                float3 posWS = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 nWS = normalize(UnityObjectToWorldNormal(v.normal));
                posWS += nWS * _OutlineWidth;
                o.pos = UnityWorldToClipPos(posWS);
                if (_OutlineOn < 0.5) o.pos = float4(2, 2, 2, 1);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target { return fixed4(_OutlineColor.rgb, 1); }
            ENDCG
        }
    }
    Fallback "Legacy Shaders/VertexLit"
}

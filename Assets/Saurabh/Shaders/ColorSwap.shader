// ColorSwap.shader
// Helper for ColorSwapManager.cs. It copies a texture and changes up to 8 chosen colors on the way.
// It is not used on objects directly: the manager runs it once each time you change a setting.
Shader "Hidden/ColorSwap"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} }

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert_img          // Unity's ready-made vertex step for copying an image
            #pragma fragment frag
            #include "UnityCG.cginc"

            #define MAX_SWAPS 8              // must be the same number as MaxSwaps in ColorSwapManager.cs

            sampler2D _MainTex;
            int _SwapCount;                  // how many swaps are really used
            float4 _PickColors[MAX_SWAPS];   // the colors to look for
            float4 _NewColors[MAX_SWAPS];    // the colors to put there
            float4 _Settings[MAX_SWAPS];     // x = range, y = softness

            // Unity stores colors as "linear" light values. These two functions convert
            // them to the normal hex-code values you see in a color picker, and back again.
            float3 ToHexSpace(float3 c)
            {
                return lerp(c * 12.92, 1.055 * pow(max(c, 0.0031308), 1.0 / 2.4) - 0.055, step(0.0031308, c));
            }
            float3 ToLinearSpace(float3 c)
            {
                return lerp(c / 12.92, pow((c + 0.055) / 1.055, 2.4), step(0.04045, c));
            }

            float4 frag (v2f_img i) : SV_Target
            {
                float4 tex = tex2D(_MainTex, i.uv);
                float3 original = ToHexSpace(tex.rgb);
                float3 result = original;

                for (int n = 0; n < _SwapCount; n++)
                {
                    // Always compare with the ORIGINAL color, so one swap can't trigger the next one
                    float difference = distance(original, _PickColors[n].rgb);

                    // 1 = full match, 0 = leave it alone, in between = soft edge
                    float match = 1.0 - saturate((difference - _Settings[n].x) / max(_Settings[n].y, 0.0001));

                    // Move the color by (new - picked). Painted light and dark details are kept.
                    result += (_NewColors[n].rgb - _PickColors[n].rgb) * match;
                }

                return float4(ToLinearSpace(saturate(result)), tex.a);
            }
            ENDHLSL
        }
    }
}

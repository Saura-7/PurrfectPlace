// ToonEdgeLines.shader
// Draws thin ink lines over the whole picture: outer edges AND inner edges.
// It is a "full screen" shader: it runs once for every pixel on the screen, after the
// solid objects are drawn, and asks "is there an edge here?"
//
// Two clues are used for every pixel:
//   1. DEPTH  - how far away is it? A sudden jump means one object ends in front of another (outer edge).
//   2. NORMAL - which way does the surface face? A sudden change means a corner or fold (inner edge).
Shader "FullScreen/ToonEdgeLines"
{
    // These show up as sliders on the material
    Properties
    {
        _LineColor ("Line Color", Color) = (0.11, 0.08, 0.07, 1)
        _Thickness ("Line Thickness (pixels)", Range(1, 4)) = 2
        _DepthThreshold ("Outer Edge Threshold (lower = more lines)", Range(0.002, 0.2)) = 0.02
        _NormalThreshold ("Inner Edge Threshold (lower = more lines)", Range(0.05, 1.5)) = 0.4
        _FadeStart ("Fade Start (metres)", Float) = 25
        _FadeEnd ("Fade End (metres)", Float) = 60
    }

    HLSLINCLUDE

    #pragma vertex Vert
    #pragma target 4.5
    #pragma only_renderers d3d11 playstation xboxone xboxseries vulkan metal switch

    // Unity's helper files: CustomPassCommon gives us Vert and LoadCameraDepth, NormalBuffer lets us read normals
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipeline/RenderPass/CustomPass/CustomPassCommon.hlsl"
    #include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/NormalBuffer.hlsl"

    float4 _LineColor;
    float _Thickness;
    float _DepthThreshold;
    float _NormalThreshold;
    float _FadeStart;
    float _FadeEnd;

    // Keeps a pixel position inside the screen, so we never read outside the picture
    uint2 ClampToScreen(int2 pixel)
    {
        return (uint2)clamp(pixel, int2(0, 0), int2(_ScreenSize.xy) - 1);
    }

    // Raw depth: bigger = closer, 0 = nothing there (sky)
    float ReadDepth(int2 pixel)
    {
        return LoadCameraDepth(ClampToScreen(pixel));
    }

    // The direction the surface is facing at this pixel
    float3 ReadNormal(int2 pixel)
    {
        NormalData data;
        DecodeFromNormalBuffer(ClampToScreen(pixel), data);
        return data.normalWS;
    }

    float4 EdgePass(Varyings varyings) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(varyings);

        int2 pixel = int2(varyings.positionCS.xy);      // the pixel we are colouring
        float centre = ReadDepth(pixel);
        if (centre <= 0.0) return float4(0, 0, 0, 0);   // empty sky: draw nothing

        int t = max(1, (int)round(_Thickness));         // how many pixels away we look

        // ---------- CLUE 1: DEPTH (outer edges) ----------
        // On a flat surface, the middle depth is exactly halfway between its two neighbours,
        // so (2 x middle - left - right) is 0, even on a floor seen at a low angle.
        // If it is clearly above 0, the middle is in FRONT of a neighbour: an outer edge.
        float sideways = 2.0 * centre - ReadDepth(pixel + int2(-t, 0)) - ReadDepth(pixel + int2(t, 0));
        float upDown   = 2.0 * centre - ReadDepth(pixel + int2(0, -t)) - ReadDepth(pixel + int2(0, t));
        // Dividing by "centre" makes it a percentage, so it works the same near and far
        float depthJump = max(sideways, upDown) / centre;

        // ---------- CLUE 2: NORMALS (inner edges) ----------
        // Compare two diagonal pairs around the pixel, like an X
        int a = t / 2;          // half the thickness, rounded down
        int b = t - a;          // the other half
        float3 diagonal1 = ReadNormal(pixel + int2(b, b))  - ReadNormal(pixel + int2(-a, -a));
        float3 diagonal2 = ReadNormal(pixel + int2(b, -a)) - ReadNormal(pixel + int2(-a, b));
        float normalChange = max(length(diagonal1), length(diagonal2));   // 0 = same direction, 1.41 = a 90 degree corner

        // ---------- IS IT AN EDGE? ----------
        // smoothstep gives 0 below the threshold, 1 above it, and a soft step in between
        float outerLine = smoothstep(_DepthThreshold,  _DepthThreshold * 1.5,  depthJump);
        float innerLine = smoothstep(_NormalThreshold, _NormalThreshold * 1.2, normalChange);
        float ink = max(outerLine, innerLine);

        // Fade far lines out, so distant objects don't turn into a dark scribble
        float metres = LinearEyeDepth(centre, _ZBufferParams);
        ink *= 1.0 - smoothstep(_FadeStart, max(_FadeEnd, _FadeStart + 0.01), metres);

        // Alpha = how much ink covers the picture here (0 = untouched, 1 = full line colour)
        return float4(_LineColor.rgb, ink * _LineColor.a);
    }

    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" }
        Pass
        {
            Name "Custom Pass 0"

            ZWrite Off                          // we only draw ink, we don't change depth
            ZTest Always                        // run on every pixel
            Blend SrcAlpha OneMinusSrcAlpha     // lay the ink over the picture using alpha
            Cull Off

            HLSLPROGRAM
                #pragma fragment EdgePass
            ENDHLSL
        }
    }
    Fallback Off
}

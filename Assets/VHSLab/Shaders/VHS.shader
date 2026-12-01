// VHSLab: port of the three UE after-tonemapping blendables from YourHappyPlace (level 0):
//   pass 0 "Lens"
//   pass 1 "Soften"  (not in the game: softens the crisp Unity image before sharpening, see README)    <- /Game/PostProcessing/LensDistortion (Intensity 0.3, AreaRadius 1, AreaFalloff 2)
//   pass 2 "Sharpen" <- /Game/PostProcessing/Sharpen2      (SharpenIntensity 5, Offset 5, Intensity 1)
//   pass 3 "Clamp"   <- /Game/PostProcessing/P_DigiClamp   (output clamped to 13..204 of 255, measured on game frames)
// The UE shader code itself was not recovered (DXIL only); Lens and Sharpen are reconstructions, Clamp matches measurements.
// All math runs in display (sRGB) space, like UE "SceneColorAfterTonemapping". Everything outside the 4:3 frame is black.
Shader "Hidden/VHSLab/VHS"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        float4 _VHS_Lens;     // x intensity, y areaRadius, z areaFalloff, w frameAspect
        float4 _VHS_Sharpen;  // x sharpenIntensity, y offset (px at reference height), z blend, w reference height
        float4 _VHS_Clamp;    // x min, y max (display space 0..1), z 1 = linear color space
        float4 _VHS_Soften;   // x radius in px at reference height (0 = off), y frame edge softness in px at reference height

        // frame rect in uv: xy origin, zw size (frameAspect centered, pillarbox or letterbox)
        float4 FrameRect()
        {
            float aspect = _ScreenParams.x / _ScreenParams.y;
            float fw = min(1.0, _VHS_Lens.w / aspect);
            float fh = min(1.0, aspect / _VHS_Lens.w);
            return float4((1.0 - fw) * 0.5, (1.0 - fh) * 0.5, fw, fh);
        }
        // 1 inside the frame, smooth ramp to 0 over _VHS_Soften.y px at its side edges (game: ~12 px at 1080p)
        float FrameMask(float2 uv, float4 fr)
        {
            float2 px = uv * _ScreenParams.xy;
            float2 lo = fr.xy * _ScreenParams.xy, hi = (fr.xy + fr.zw) * _ScreenParams.xy;
            float w = max(_VHS_Soften.y * (_ScreenParams.y / _VHS_Sharpen.w), 1e-3);
            float2 d = min(px - lo, hi - px);                     // distance to nearest edge, per axis
            float mx = fr.z < 0.999 ? smoothstep(0.0, w, d.x) : 1.0;
            float my = fr.w < 0.999 ? smoothstep(0.0, w, d.y) : 1.0;
            return mx * my;
        }
        float3 ToDisplay(float3 c)   { c = saturate(c); return _VHS_Clamp.z > 0.5 ? LinearToSRGB(c) : c; }
        float3 FromDisplay(float3 c) { return _VHS_Clamp.z > 0.5 ? SRGBToLinear(c) : c; }
        float3 Fetch(float2 uv)      { return SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0).rgb; }
        ENDHLSL

        Pass
        {
            Name "Lens"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                float4 fr = FrameRect();
                float2 f = (i.texcoord - fr.xy) / fr.zw;
                if (any(f < 0.0) || any(f > 1.0)) return half4(0, 0, 0, 1);
                // UE RadialGradientExponential(UV, center 0.5, radius, density): 1 at centre -> 0 at radius
                float r = length(f - 0.5);
                float m = pow(saturate(1.0 - r / max(_VHS_Lens.y, 1e-3)), _VHS_Lens.z);
                float s = 1.0 - _VHS_Lens.x * m;                                   // centre magnified -> barrel bowl
                float2 fs = 0.5 + (f - 0.5) * s;
                return half4(Fetch(fr.xy + fs * fr.zw), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Soften"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            // 13-tap disk blur: stands in for the soft, low-detail camcorder image the sharpen works on
            static const float2 k_Disk[12] = {
                float2( 1.0, 0.0), float2( 0.5, 0.866), float2(-0.5, 0.866), float2(-1.0, 0.0), float2(-0.5,-0.866), float2( 0.5,-0.866),
                float2( 0.5, 0.0), float2( 0.25, 0.433), float2(-0.25, 0.433), float2(-0.5, 0.0), float2(-0.25,-0.433), float2( 0.25,-0.433) };
            half4 Frag(Varyings i) : SV_Target
            {
                float4 fr = FrameRect();
                float2 f = (i.texcoord - fr.xy) / fr.zw;
                if (any(f < 0.0) || any(f > 1.0)) return half4(0, 0, 0, 1);
                float2 texel = 1.0 / _ScreenParams.xy;
                float2 d = _VHS_Soften.x * (_ScreenParams.y / _VHS_Sharpen.w) * texel;
                float2 lo = fr.xy + 0.5 * texel, hi = fr.xy + fr.zw - 0.5 * texel;
                float3 acc = Fetch(i.texcoord) * 2.0; float w = 2.0;
                [unroll] for (int k = 0; k < 12; k++)
                {
                    float wk = k < 6 ? 0.6 : 1.0;
                    acc += Fetch(clamp(i.texcoord + k_Disk[k] * d, lo, hi)) * wk; w += wk;
                }
                return half4(acc / w, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Sharpen"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                float4 fr = FrameRect();
                float2 f = (i.texcoord - fr.xy) / fr.zw;
                if (any(f < 0.0) || any(f > 1.0)) return half4(0, 0, 0, 1);
                float2 texel = 1.0 / _ScreenParams.xy;
                float2 d = _VHS_Sharpen.y * (_ScreenParams.y / _VHS_Sharpen.w) * texel;
                float2 lo = fr.xy + 0.5 * texel, hi = fr.xy + fr.zw - 0.5 * texel;
                float3 c = ToDisplay(Fetch(i.texcoord));
                float3 n = ToDisplay(Fetch(clamp(i.texcoord + float2( d.x, 0), lo, hi)))
                         + ToDisplay(Fetch(clamp(i.texcoord + float2(-d.x, 0), lo, hi)))
                         + ToDisplay(Fetch(clamp(i.texcoord + float2(0,  d.y), lo, hi)))
                         + ToDisplay(Fetch(clamp(i.texcoord + float2(0, -d.y), lo, hi)));
                // classic 4-tap sharpen: c*(1+4k) - k*sum(neighbours)
                float3 o = c * (1.0 + 4.0 * _VHS_Sharpen.x) - _VHS_Sharpen.x * n;
                o = lerp(c, saturate(o), _VHS_Sharpen.z);
                return half4(FromDisplay(o), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Clamp"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                float4 fr = FrameRect();
                float2 f = (i.texcoord - fr.xy) / fr.zw;
                if (any(f < 0.0) || any(f > 1.0)) return half4(0, 0, 0, 1);
                float3 c = clamp(ToDisplay(Fetch(i.texcoord)), _VHS_Clamp.x, _VHS_Clamp.y);
                c *= FrameMask(i.texcoord, fr);
                return half4(FromDisplay(c), 1);
            }
            ENDHLSL
        }
    }
}

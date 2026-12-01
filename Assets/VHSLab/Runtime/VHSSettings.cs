using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace VHSLab
{
    /// Volume override for the VHS passes (see Shaders/VHS.shader).
    /// Defaults are the values found in YourHappyPlace level 0 (UE 5.1).
    [Serializable, VolumeComponentMenu("VHSLab/VHS")]
    public sealed class VHSSettings : VolumeComponent, IPostProcessComponent
    {
        [Tooltip("Turns the VHS passes on for cameras inside this volume.")]
        public BoolParameter enabled = new BoolParameter(false);

        [Header("Frame")]
        [Tooltip("Visible frame aspect; the rest is black. Game: measured 1512x1080 on 1080p frames (about 1.40).")]
        public ClampedFloatParameter frameAspect = new ClampedFloatParameter(1.4f, 1f, 2.5f);
        [Tooltip("Soft fade at the frame side edges, px at the reference height. Game: ~12.")]
        public ClampedFloatParameter edgeSoftness = new ClampedFloatParameter(12f, 0f, 60f);

        [Header("Lens distortion (UE LensDistortion)")]
        public ClampedFloatParameter lensIntensity = new ClampedFloatParameter(0.3f, 0f, 1f);
        public ClampedFloatParameter lensAreaRadius = new ClampedFloatParameter(1f, 0.1f, 3f);
        public ClampedFloatParameter lensAreaFalloff = new ClampedFloatParameter(2f, 0.1f, 8f);

        [Header("Soften (Unity only)")]
        [Tooltip("Blur radius in px at the reference height before sharpening. 0 = off.")]
        public ClampedFloatParameter softenRadius = new ClampedFloatParameter(0f, 0f, 12f);

        [Header("Sharpen (UE Sharpen2)")]
        public ClampedFloatParameter sharpenIntensity = new ClampedFloatParameter(5f, 0f, 10f);
        [Tooltip("Tap offset in pixels at the reference height.")]
        public ClampedFloatParameter sharpenOffset = new ClampedFloatParameter(5f, 0f, 20f);
        [Tooltip("UE parameter 'Intensity': blend between original and sharpened.")]
        public ClampedFloatParameter sharpenBlend = new ClampedFloatParameter(1f, 0f, 1f);
        public MinFloatParameter referenceHeight = new MinFloatParameter(1080f, 1f);

        [Header("Output clamp (UE DigiClamp)")]
        public ClampedFloatParameter clampMin = new ClampedFloatParameter(13f / 255f, 0f, 1f);
        public ClampedFloatParameter clampMax = new ClampedFloatParameter(204f / 255f, 0f, 1f);

        public bool IsActive() => enabled.value;
    }
}

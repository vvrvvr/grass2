using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace VHSLab
{
    /// Runs Lens -> Sharpen -> Clamp after URP post-processing when a VHSSettings override is enabled.
    public class VHSRendererFeature : ScriptableRendererFeature
    {
        public RenderPassEvent passEvent = RenderPassEvent.AfterRenderingPostProcessing;
        [Tooltip("Also apply in the Scene view. Off: the warp and crop make scene navigation and picking feel wrong.")]
        public bool applyInSceneView = false;

        const string k_ShaderName = "Hidden/VHSLab/VHS";
        Material m_Material;
        VHSPass m_Pass;

        public override void Create()
        {
            m_Pass = new VHSPass { renderPassEvent = passEvent };
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var settings = VolumeManager.instance.stack.GetComponent<VHSSettings>();
            if (settings == null || !settings.IsActive()) return;
            var camType = renderingData.cameraData.cameraType;
            if (camType == CameraType.SceneView && !applyInSceneView) return;
            if (camType == CameraType.Preview || camType == CameraType.Reflection) return;
            if (m_Material == null)
            {
                var shader = Shader.Find(k_ShaderName);
                if (shader == null) return;
                m_Material = CoreUtils.CreateEngineMaterial(shader);
            }
            m_Pass.Setup(m_Material, settings);
            renderer.EnqueuePass(m_Pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(m_Material);
            m_Material = null;
        }

        class VHSPass : ScriptableRenderPass
        {
            static readonly int s_Lens = Shader.PropertyToID("_VHS_Lens");
            static readonly int s_Sharpen = Shader.PropertyToID("_VHS_Sharpen");
            static readonly int s_Clamp = Shader.PropertyToID("_VHS_Clamp");
            static readonly int s_Soften = Shader.PropertyToID("_VHS_Soften");
            Material m_Mat;

            public VHSPass()
            {
                requiresIntermediateTexture = true;
                profilingSampler = new ProfilingSampler("VHSLab");
            }

            public void Setup(Material mat, VHSSettings s)
            {
                m_Mat = mat;
                mat.SetVector(s_Lens, new Vector4(s.lensIntensity.value, s.lensAreaRadius.value, s.lensAreaFalloff.value, s.frameAspect.value));
                mat.SetVector(s_Sharpen, new Vector4(s.sharpenIntensity.value, s.sharpenOffset.value, s.sharpenBlend.value, s.referenceHeight.value));
                bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
                mat.SetVector(s_Clamp, new Vector4(s.clampMin.value, s.clampMax.value, linear ? 1f : 0f, 0f));
                mat.SetVector(s_Soften, new Vector4(s.softenRadius.value, s.edgeSoftness.value, 0f, 0f));
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var cam = frameData.Get<UniversalCameraData>();
                if (cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
                var res = frameData.Get<UniversalResourceData>();
                if (res.isActiveTargetBackBuffer || m_Mat == null) return;

                TextureHandle src = res.activeColorTexture;
                TextureDesc desc = renderGraph.GetTextureDesc(src);
                desc.clearBuffer = false;
                desc.name = "_VHS_A";
                TextureHandle a = renderGraph.CreateTexture(desc);
                desc.name = "_VHS_B";
                TextureHandle b = renderGraph.CreateTexture(desc);

                renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(src, a, m_Mat, 0), "VHS Lens");
                renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(a, b, m_Mat, 1), "VHS Soften");
                renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(b, a, m_Mat, 2), "VHS Sharpen");
                renderGraph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(a, src, m_Mat, 3), "VHS Clamp");
            }
        }
    }
}

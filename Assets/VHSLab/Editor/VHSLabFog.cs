using System;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace VHSLab.EditorTools
{
    /// Hooks up the free "URP Volumetric Fog" package (com.cqf.urpvolumetricfog) to the VHSLab look.
    /// Works through reflection, so VHSLab still compiles if the package is removed.
    /// The fog lives in the VHSLab Volume profile (override "Custom/Volumetric Fog"): tweak it there.
    /// The game has no sun, so the fog is lit by a dedicated directional "VHSLab Fog Light" that lights
    /// no objects (rendering layer 8 only) and casts no shadows: it only feeds the fog's in-scattering.
    public static class VHSLabFog
    {
        public const string FogComponentType = "VolumetricFogVolumeComponent";
        public const string FogFeatureType = "VolumetricFogRendererFeature";
        public const int FogOnlyRenderingLayer = 7;   // "Layer 8" in the rendering layer list; no renderer uses it

        static Type FindType(string name) =>
            AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name, false)).FirstOrDefault(t => t != null)
            ?? AppDomain.CurrentDomain.GetAssemblies().SelectMany(a => { try { return a.GetTypes(); } catch { return new Type[0]; } })
                   .FirstOrDefault(t => t.Name == name);

        [MenuItem("VHSLab/Fog: setup (active scene)")]
        public static void Setup()
        {
            var compT = FindType(FogComponentType); var featT = FindType(FogFeatureType);
            if (compT == null || featT == null) { VHSLabEditor.Log("fog package not found (com.cqf.urpvolumetricfog)"); return; }

            AddFeature(featT);
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VHSLabEditor.ProfilePath);
            if (profile == null) { VHSLabEditor.Log("run VHSLab/Setup first"); return; }

            var comp = profile.components.FirstOrDefault(c => c != null && c.GetType() == compT);
            bool created = comp == null;
            if (created)
            {
                comp = profile.Add(compT, false);
                comp.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(comp, profile);
                // starting values for a light street haze (metres); only on first setup, later edits stay yours
                Set(comp, "enabled", true);
                Set(comp, "distance", 120f);
                Set(comp, "baseHeight", 0f);
                Set(comp, "maximumHeight", 14f);
                Set(comp, "density", 0.3f);
                Set(comp, "attenuationDistance", 70f);
                Set(comp, "enableMainLightContribution", true);
                Set(comp, "anisotropy", 0.25f);
                Set(comp, "scattering", 0.2f);
                Set(comp, "tint", Color.white);
                Set(comp, "enableAdditionalLightsContribution", false);
                Set(comp, "maxSteps", 96);
                Set(comp, "blurIterations", 2);
            }
            comp.active = true;
            EditorUtility.SetDirty(comp); EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            EnsureFogLight();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            VHSLabEditor.Log("fog setup done" + (created ? " (new override with starting values)" : " (existing override kept)"));
        }

        static void AddFeature(Type featT)
        {
            var asset = (QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;
            var so = new SerializedObject(asset);
            var data = so.FindProperty("m_RendererDataList").GetArrayElementAtIndex(so.FindProperty("m_DefaultRendererIndex").intValue).objectReferenceValue as ScriptableRendererData;
            if (data.rendererFeatures.Any(f => f != null && f.GetType() == featT)) { VHSLabEditor.Log("fog feature already on " + data.name); return; }
            var feature = (ScriptableRendererFeature)ScriptableObject.CreateInstance(featT);
            feature.name = "VolumetricFog";
            AssetDatabase.AddObjectToAsset(feature, data);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId);
            var dso = new SerializedObject(data);
            var feats = dso.FindProperty("m_RendererFeatures"); var map = dso.FindProperty("m_RendererFeatureMap");
            feats.arraySize++; feats.GetArrayElementAtIndex(feats.arraySize - 1).objectReferenceValue = feature;
            map.arraySize++; map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
            dso.ApplyModifiedProperties(); EditorUtility.SetDirty(data); AssetDatabase.SaveAssets();
            VHSLabEditor.Log("fog feature added to " + AssetDatabase.GetAssetPath(data));
        }

        public static Light EnsureFogLight()
        {
            var root = GameObject.Find("VHSLab");
            if (root == null) { VHSLabEditor.Log("no VHSLab object in scene"); return null; }
            var t = root.transform.Find("VHSLab Fog Light");
            Light l;
            if (t == null)
            {
                var go = new GameObject("VHSLab Fog Light");
                go.transform.SetParent(root.transform, false);
                go.transform.rotation = Quaternion.Euler(70f, 30f, 0f);   // overcast: light from high above
                l = go.AddComponent<Light>();
                l.type = LightType.Directional;
                l.color = new Color(0.62f, 0.68f, 0.78f);
                l.intensity = 1.2f;
            }
            else l = t.GetComponent<Light>();
            l.shadows = LightShadows.None;
            // lights no objects: URP reads the layer from the additional light data, not from Light.renderingLayerMask
            l.GetUniversalAdditionalLightData().renderingLayers = (RenderingLayerMask)(1u << FogOnlyRenderingLayer);
            l.renderingLayerMask = 1 << FogOnlyRenderingLayer;
            l.enabled = true;
            RenderSettings.sun = l;
            return l;
        }

        static VolumeComponent FogComp()
        {
            var compT = FindType(FogComponentType);
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VHSLabEditor.ProfilePath);
            return profile == null || compT == null ? null : profile.components.FirstOrDefault(c => c != null && c.GetType() == compT);
        }

        /// Sets a VolumeParameter field by name and marks it overridden.
        public static void Set(VolumeComponent comp, string field, object value)
        {
            var f = comp.GetType().GetField(field);
            if (f == null) { VHSLabEditor.Log("fog: no parameter " + field); return; }
            var p = f.GetValue(comp);
            var valT = p.GetType().GetProperty("value").PropertyType;
            object v = value;
            if (valT == typeof(float)) v = Convert.ToSingle(value, CultureInfo.InvariantCulture);
            else if (valT == typeof(int)) v = Convert.ToInt32(value, CultureInfo.InvariantCulture);
            else if (valT == typeof(bool) && value is string bs) v = bs == "1" || bs.ToLowerInvariant() == "true";
            p.GetType().GetMethod("Override", new[] { valT }).Invoke(p, new[] { v });
        }

        /// Command: fogset <param> <value>   (param "light.intensity" / "light.color r g b" for the fog light)
        public static void Command(string[] a)
        {
            if (a[1] == "light.intensity") { var l = EnsureFogLight(); l.intensity = float.Parse(a[2], CultureInfo.InvariantCulture); }
            else if (a[1] == "light.color") { var l = EnsureFogLight(); l.color = new Color(F(a[2]), F(a[3]), F(a[4])); }
            else
            {
                var comp = FogComp(); if (comp == null) { VHSLabEditor.Log("fog override missing"); return; }
                object v = a[2];
                var f = comp.GetType().GetField(a[1]);
                if (f != null && f.GetValue(comp).GetType().GetProperty("value").PropertyType == typeof(Color))
                    v = new Color(F(a[2]), F(a[3]), F(a[4]), 1f);
                Set(comp, a[1], v);
                EditorUtility.SetDirty(comp); AssetDatabase.SaveAssets();
            }
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            VHSLabEditor.Log("fogset " + string.Join(" ", a.Skip(1)));
        }

        static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
    }
}

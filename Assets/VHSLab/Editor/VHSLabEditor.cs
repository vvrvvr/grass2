using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace VHSLab.EditorTools
{
    [Serializable] public class CameraPreset { public float verticalFov = 93.9f; public float nearClip = 0.05f; public bool addHandheld = true; }
    [Serializable] public class SkyPreset
    {
        public string hdriPath; public float exposure = 1f; public float rotation; public float[] tint = { 0.5f, 0.5f, 0.5f };
        public float ambientIntensity = 1f; public float reflectionIntensity = 1f; public bool disableDirectionalLights = true; public bool disableFog = true;
    }
    [Serializable] public class PostPreset
    {
        public float postExposure, contrast, saturation; public float[] colorFilter = { 1, 1, 1 }; public float gamma;
        public float bloomThreshold, bloomIntensity, bloomScatter; public string bloomDirtPath; public float bloomDirtIntensity;
        public float chromaticAberration, vignetteIntensity, vignetteSmoothness, filmGrainIntensity, filmGrainResponse;
        public float motionBlurIntensity, motionBlurClamp; public bool dofEnabled; public float dofFocusDistance, dofFocalLength, dofAperture;
    }
    [Serializable] public class VhsPreset
    {
        public float frameAspect, edgeSoftness, softenRadius, lensIntensity, lensAreaRadius, lensAreaFalloff, sharpenIntensity, sharpenOffset, sharpenBlend, referenceHeight, clampMin, clampMax;
    }
    [Serializable] public class Preset { public string notes; public CameraPreset camera; public SkyPreset sky; public PostPreset post; public VhsPreset vhs; }

    public static class VHSLabEditor
    {
        public const string Root = "Assets/VHSLab";
        public const string PresetPath = Root + "/Data/level0_preset.json";
        public const string ProfilePath = Root + "/Data/VHS_Level0_Profile.asset";
        public const string SkyMatPath = Root + "/Sky/VHS_Sky.mat";
        public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
        public static string OutDir { get { var d = Path.Combine(ProjectRoot, "VHSLab_Out"); Directory.CreateDirectory(d); return d; } }

        public static void Log(string msg)
        {
            Debug.Log("[VHSLab] " + msg);
            File.AppendAllText(Path.Combine(OutDir, "log.txt"), DateTime.Now.ToString("HH:mm:ss ") + msg + "\n");
        }

        static Preset LoadPreset() => JsonUtility.FromJson<Preset>(File.ReadAllText(Path.Combine(ProjectRoot, PresetPath)));

        [MenuItem("VHSLab/Setup (active scene)")]
        public static void Setup()
        {
            var p = LoadPreset();
            AddRendererFeature();
            var profile = BuildProfile(p);
            var sky = BuildSky(p);
            ApplyToScene(p, profile, sky);
            AssetDatabase.SaveAssets();
            Log("setup done for scene '" + SceneManager.GetActiveScene().name + "' (scene not saved)");
        }

        [MenuItem("VHSLab/Update profile from preset")]
        public static void UpdateProfile()
        {
            var p = LoadPreset();
            BuildProfile(p); BuildSky(p);
            var state = UnityEngine.Object.FindFirstObjectByType<VHSLabSceneState>();
            if (state != null && state.camera != null) { state.camera.fieldOfView = p.camera.verticalFov; }
            RenderSettings.ambientIntensity = p.sky.ambientIntensity;
            RenderSettings.reflectionIntensity = p.sky.reflectionIntensity;
            DynamicGI.UpdateEnvironment();
            AssetDatabase.SaveAssets();
            Log("profile updated from preset");
        }

        // ---------- renderer feature ----------
        public static void AddRendererFeature()
        {
            var asset = (QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;
            if (asset == null) { Log("no URP asset active"); return; }
            var so = new SerializedObject(asset);
            var list = so.FindProperty("m_RendererDataList");
            int def = so.FindProperty("m_DefaultRendererIndex").intValue;
            var data = list.GetArrayElementAtIndex(def).objectReferenceValue as ScriptableRendererData;
            if (data == null) { Log("no renderer data"); return; }
            if (data.rendererFeatures.Any(f => f is VHSRendererFeature)) { Log("feature already on " + data.name); return; }

            var feature = ScriptableObject.CreateInstance<VHSRendererFeature>();
            feature.name = "VHSLab";
            AssetDatabase.AddObjectToAsset(feature, data);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out string _, out long localId);
            var dso = new SerializedObject(data);
            var feats = dso.FindProperty("m_RendererFeatures");
            var map = dso.FindProperty("m_RendererFeatureMap");
            feats.arraySize++; feats.GetArrayElementAtIndex(feats.arraySize - 1).objectReferenceValue = feature;
            map.arraySize++; map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
            dso.ApplyModifiedProperties();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            Log("feature added to " + AssetDatabase.GetAssetPath(data));
        }

        // ---------- volume profile ----------
        static T Comp<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet(out T c))
            {
                c = profile.Add<T>(false);
                c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(c, profile);
            }
            c.active = true;
            return c;
        }

        public static VolumeProfile BuildProfile(Preset p)
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, ProfilePath); }
            var q = p.post;

            var tm = Comp<Tonemapping>(profile); tm.mode.Override(TonemappingMode.ACES);

            var ca = Comp<ColorAdjustments>(profile);
            ca.postExposure.Override(q.postExposure); ca.contrast.Override(q.contrast); ca.saturation.Override(q.saturation);
            ca.colorFilter.Override(new Color(q.colorFilter[0], q.colorFilter[1], q.colorFilter[2], 1f));

            var lgg = Comp<LiftGammaGain>(profile); lgg.gamma.Override(new Vector4(1f, 1f, 1f, q.gamma));

            var bloom = Comp<Bloom>(profile);
            bloom.threshold.Override(q.bloomThreshold); bloom.intensity.Override(q.bloomIntensity); bloom.scatter.Override(q.bloomScatter);
            var dirt = AssetDatabase.LoadAssetAtPath<Texture2D>(q.bloomDirtPath);
            if (dirt != null) { bloom.dirtTexture.Override(dirt); bloom.dirtIntensity.Override(q.bloomDirtIntensity); }

            Comp<ChromaticAberration>(profile).intensity.Override(q.chromaticAberration);
            var vig = Comp<Vignette>(profile); vig.intensity.Override(q.vignetteIntensity); vig.smoothness.Override(q.vignetteSmoothness);
            var fg = Comp<FilmGrain>(profile); fg.type.Override(FilmGrainLookup.Medium3); fg.intensity.Override(q.filmGrainIntensity); fg.response.Override(q.filmGrainResponse);
            var mb = Comp<MotionBlur>(profile); mb.mode.Override(MotionBlurMode.CameraOnly); mb.intensity.Override(q.motionBlurIntensity); mb.clamp.Override(q.motionBlurClamp);

            var dof = Comp<DepthOfField>(profile);
            dof.mode.Override(q.dofEnabled ? DepthOfFieldMode.Bokeh : DepthOfFieldMode.Off);
            dof.focusDistance.Override(q.dofFocusDistance); dof.focalLength.Override(q.dofFocalLength); dof.aperture.Override(q.dofAperture);

            var v = p.vhs; var vhs = Comp<VHSSettings>(profile);
            vhs.enabled.Override(true);
            vhs.frameAspect.Override(v.frameAspect);
            vhs.edgeSoftness.Override(v.edgeSoftness);
            vhs.lensIntensity.Override(v.lensIntensity); vhs.lensAreaRadius.Override(v.lensAreaRadius); vhs.lensAreaFalloff.Override(v.lensAreaFalloff);
            vhs.softenRadius.Override(v.softenRadius);
            vhs.sharpenIntensity.Override(v.sharpenIntensity); vhs.sharpenOffset.Override(v.sharpenOffset); vhs.sharpenBlend.Override(v.sharpenBlend);
            vhs.referenceHeight.Override(v.referenceHeight);
            vhs.clampMin.Override(v.clampMin); vhs.clampMax.Override(v.clampMax);

            EditorUtility.SetDirty(profile);
            foreach (var c in profile.components) EditorUtility.SetDirty(c);
            return profile;
        }

        // ---------- sky ----------
        public static Material BuildSky(Preset p)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture>(p.sky.hdriPath);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(SkyMatPath);
            if (mat == null) { mat = new Material(Shader.Find("Skybox/Panoramic")); AssetDatabase.CreateAsset(mat, SkyMatPath); }
            mat.SetTexture("_MainTex", tex);
            mat.SetFloat("_Exposure", p.sky.exposure);
            mat.SetFloat("_Rotation", p.sky.rotation);
            mat.SetColor("_Tint", new Color(p.sky.tint[0], p.sky.tint[1], p.sky.tint[2], 1f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ---------- scene ----------
        static Camera FindCamera()
        {
            if (Camera.main != null) return Camera.main;
            return UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).FirstOrDefault(c => c.cameraType == CameraType.Game);
        }

        public static void ApplyToScene(Preset p, VolumeProfile profile, Material sky)
        {
            var root = GameObject.Find("VHSLab") ?? new GameObject("VHSLab");
            var state = root.GetComponent<VHSLabSceneState>() ?? root.AddComponent<VHSLabSceneState>();
            var cam = FindCamera();
            if (!state.recorded)
            {
                state.prevSkybox = RenderSettings.skybox;
                state.prevAmbientMode = (int)RenderSettings.ambientMode;
                state.prevAmbientIntensity = RenderSettings.ambientIntensity;
                state.prevReflectionIntensity = RenderSettings.reflectionIntensity;
                state.prevFog = RenderSettings.fog;
                state.camera = cam;
                if (cam != null) { state.prevFov = cam.fieldOfView; state.prevNear = cam.nearClipPlane; }
                if (p.sky.disableDirectionalLights)
                    state.disabledLights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
                        .Where(l => l.type == LightType.Directional && l.enabled).ToArray();
                state.recorded = true;
            }

            var vol = root.GetComponent<Volume>() ?? root.AddComponent<Volume>();
            vol.isGlobal = true; vol.priority = 100; vol.sharedProfile = profile;

            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = p.sky.ambientIntensity;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = p.sky.reflectionIntensity;
            if (p.sky.disableFog) RenderSettings.fog = false;
            foreach (var l in state.disabledLights) if (l != null) l.enabled = false;
            DynamicGI.UpdateEnvironment();

            if (cam != null)
            {
                cam.fieldOfView = p.camera.verticalFov;
                cam.nearClipPlane = p.camera.nearClip;
                cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
                if (p.camera.addHandheld && cam.GetComponent<VHSHandheldCamera>() == null) cam.gameObject.AddComponent<VHSHandheldCamera>();
            }
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }

        [MenuItem("VHSLab/Revert (active scene)")]
        public static void Revert()
        {
            var state = UnityEngine.Object.FindFirstObjectByType<VHSLabSceneState>();
            if (state == null) { Log("nothing to revert"); return; }
            RenderSettings.skybox = state.prevSkybox;
            RenderSettings.ambientMode = (AmbientMode)state.prevAmbientMode;
            RenderSettings.ambientIntensity = state.prevAmbientIntensity;
            RenderSettings.reflectionIntensity = state.prevReflectionIntensity;
            RenderSettings.fog = state.prevFog;
            foreach (var l in state.disabledLights) if (l != null) l.enabled = true;
            if (state.camera != null)
            {
                state.camera.fieldOfView = state.prevFov; state.camera.nearClipPlane = state.prevNear;
                var hh = state.camera.GetComponent<VHSHandheldCamera>(); if (hh != null) UnityEngine.Object.DestroyImmediate(hh);
            }
            UnityEngine.Object.DestroyImmediate(state.gameObject);
            DynamicGI.UpdateEnvironment();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Log("reverted");
        }

        // ---------- capture ----------
        [MenuItem("VHSLab/Capture Game camera")] static void CaptureGameMenu() => Capture("game", "game_" + DateTime.Now.ToString("HHmmss"));
        [MenuItem("VHSLab/Capture from Scene view")] static void CaptureSceneMenu() => Capture("scene", "scene_" + DateTime.Now.ToString("HHmmss"));

        public static void Capture(string mode, string name, int w = 1920, int h = 1080)
        {
            var src = FindCamera();
            if (src == null) { Log("no camera"); return; }
            Camera cam = src; GameObject tmp = null;
            var sv = SceneView.lastActiveSceneView;
            if (mode == "scene" && sv != null)
            {
                tmp = new GameObject("VHSLab_CaptureCam") { hideFlags = HideFlags.HideAndDontSave };
                cam = tmp.AddComponent<Camera>();
                cam.CopyFrom(src);
                var d = cam.GetUniversalAdditionalCameraData();
                d.renderPostProcessing = true;
                d.volumeLayerMask = src.GetUniversalAdditionalCameraData().volumeLayerMask;
                cam.transform.SetPositionAndRotation(sv.camera.transform.position, sv.camera.transform.rotation);
            }
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            try
            {
                var req = new RenderPipeline.StandardRequest { destination = rt };
                if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
                else { var prev = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev; }
                var prevActive = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
                RenderTexture.active = prevActive;
                var path = Path.Combine(OutDir, name + ".png");
                File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                Log("captured " + path + " cam=" + cam.transform.position + " rot=" + cam.transform.eulerAngles);
            }
            finally { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); if (tmp != null) UnityEngine.Object.DestroyImmediate(tmp); }
        }

        public static void SetSceneView(Vector3 pos, Vector3 euler)
        {
            var sv = SceneView.lastActiveSceneView; if (sv == null) return;
            sv.LookAtDirect(pos + Quaternion.Euler(euler) * Vector3.forward * 1f, Quaternion.Euler(euler), 1f);
            sv.Repaint();
        }
    }

    /// Lets an external tool drive the editor: write commands to <project>/VHSLab_Out/cmd.txt, one per line.
    ///   setup | update | revert | capture game <name> | capture scene <name> | describe
    [InitializeOnLoad]
    static class VHSLabCommands
    {
        static double s_Next;
        static VHSLabCommands() { EditorApplication.update += Tick; }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup < s_Next) return;
            s_Next = EditorApplication.timeSinceStartup + 1.0;
            var f = Path.Combine(VHSLabEditor.OutDir, "cmd.txt");
            if (!File.Exists(f)) return;
            string[] lines;
            try { lines = File.ReadAllLines(f); File.Delete(f); } catch { return; }
            foreach (var raw in lines)
            {
                var a = raw.Trim().Split(' ');
                if (a.Length == 0 || a[0].Length == 0) continue;
                try
                {
                    switch (a[0])
                    {
                        case "setup": VHSLabEditor.Setup(); break;
                        case "update": VHSLabEditor.UpdateProfile(); break;
                        case "revert": VHSLabEditor.Revert(); break;
                        case "capture": VHSLabEditor.Capture(a[1], a[2]); break;
                        case "describe": Describe(); break;
                        case "console": DumpConsole(); break;
                        case "fog": VHSLabFog.Setup(); break;
                        case "fogset": VHSLabFog.Command(a); break;
                        case "savecopy":
                        {
                            var sc = SceneManager.GetActiveScene();
                            Directory.CreateDirectory(Path.Combine(VHSLabEditor.ProjectRoot, Path.GetDirectoryName(a[1])));
                            bool ok = EditorSceneManager.SaveScene(sc, a[1], true);
                            AssetDatabase.Refresh();
                            VHSLabEditor.Log("savecopy " + a[1] + " ok=" + ok);
                            break;
                        }
                        case "view":
                        {
                            float[] v = a.Skip(1).Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                            VHSLabEditor.SetSceneView(new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5]));
                            VHSLabEditor.Log("view set");
                            break;
                        }
                        case "cam":
                        {
                            float[] v = a.Skip(1).Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                            var st = UnityEngine.Object.FindFirstObjectByType<VHSLabSceneState>();
                            var c = st != null && st.camera != null ? st.camera : Camera.main;
                            var hh = c.GetComponent<VHSHandheldCamera>(); if (hh != null) hh.enabled = false;
                            c.transform.SetPositionAndRotation(new Vector3(v[0], v[1], v[2]), Quaternion.Euler(v[3], v[4], v[5]));
                            if (hh != null) hh.enabled = true;
                            VHSLabEditor.Log("cam set");
                            break;
                        }
                        default: VHSLabEditor.Log("unknown command " + raw); break;
                    }
                }
                catch (Exception e) { VHSLabEditor.Log("ERROR " + raw + ": " + e); }
            }
        }

        // Writes the current Console entries (errors and warnings with their first lines) to the VHSLab log.
        static void DumpConsole()
        {
            var asm = typeof(UnityEditor.Editor).Assembly;
            var le = asm.GetType("UnityEditor.LogEntries"); var entryT = asm.GetType("UnityEditor.LogEntry");
            var bf = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            int n = (int)le.GetMethod("StartGettingEntries", bf).Invoke(null, null);
            try
            {
                var e = Activator.CreateInstance(entryT);
                var get = le.GetMethod("GetEntryInternal", bf);
                var msgF = entryT.GetField("message"); var modeF = entryT.GetField("mode");
                VHSLabEditor.Log("console entries: " + n);
                for (int i = 0; i < n; i++)
                {
                    get.Invoke(null, new object[] { i, e });
                    var msg = (string)msgF.GetValue(e);
                    VHSLabEditor.Log("  [" + modeF.GetValue(e) + "] " + string.Join(" | ", msg.Split('\n').Take(6)));
                }
            }
            finally { le.GetMethod("EndGettingEntries", bf).Invoke(null, null); }
        }

        static void Describe()
        {
            var s = SceneManager.GetActiveScene();
            VHSLabEditor.Log("scene " + s.name + " path=" + s.path + " dirty=" + s.isDirty);
            foreach (var go in s.GetRootGameObjects())
                VHSLabEditor.Log("  root " + go.name + " pos=" + go.transform.position + " active=" + go.activeSelf);
            foreach (var c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
                VHSLabEditor.Log("  camera " + c.name + " pos=" + c.transform.position + " rot=" + c.transform.eulerAngles + " fov=" + c.fieldOfView);
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                VHSLabEditor.Log("  light " + l.name + " " + l.type + " I=" + l.intensity + " on=" + l.enabled);
            var sv = SceneView.lastActiveSceneView;
            if (sv != null) VHSLabEditor.Log("  sceneview pos=" + sv.camera.transform.position + " rot=" + sv.camera.transform.eulerAngles);
            VHSLabEditor.Log("  fog=" + RenderSettings.fog + " skybox=" + (RenderSettings.skybox ? RenderSettings.skybox.name : "none") + " ambient=" + RenderSettings.ambientMode);
        }
    }
}

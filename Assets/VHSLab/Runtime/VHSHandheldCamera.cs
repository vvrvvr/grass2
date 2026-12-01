using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace VHSLab
{
    /// Handheld camcorder sway, port of the game's LegacyCameraShake blueprints (Perlin waveform).
    /// Idle = BP CameraShake (always on), Walk/Run = WalkCamShake/RunCamShake (while moving).
    /// UE units: location in cm, rotation in degrees, frequency in Hz.
    [ExecuteAlways, RequireComponent(typeof(Camera))]
    public class VHSHandheldCamera : MonoBehaviour
    {
        [Serializable]
        public struct Osc { public float amplitude, frequency; public Osc(float a, float f) { amplitude = a; frequency = f; } }

        [Serializable]
        public class Shake
        {
            public Osc pitch, yaw, roll;   // degrees
            public Osc x, y, z;            // cm (UE: X forward, Y right, Z up)
        }

        public bool runInEditMode = false;
        [Range(0f, 2f)] public float scale = 1f;

        [Tooltip("UE BP CameraShake: duration 300 s, always on")]
        public Shake idle = new Shake
        {
            pitch = new Osc(3f, 0.2f), yaw = new Osc(4f, 0.3f), roll = new Osc(1f, 0.5f),
            x = new Osc(0.5f, 0.5f), y = new Osc(1f, 0.5f), z = new Osc(1.5f, 0.5f)
        };
        [Tooltip("UE WalkCamShake")]
        public Shake walk = new Shake
        {
            pitch = new Osc(2f, 2f), yaw = new Osc(0.7f, 3.5f), roll = new Osc(2f, 2f),
            x = new Osc(0.25f, 2f), y = new Osc(0.25f, 2f), z = new Osc(5f, 2f)
        };
        [Tooltip("UE RunCamShake")]
        public Shake run = new Shake
        {
            pitch = new Osc(3f, 4f), yaw = new Osc(1.5f, 3.5f), roll = new Osc(4f, 3f),
            x = new Osc(0.4f, 2f), y = new Osc(0.4f, 2f), z = new Osc(7f, 3f)
        };

        [Tooltip("0 = idle, 1 = walk, 2 = run. Set by your controller, or left on Auto.")]
        [Range(0f, 2f)] public float moveState = 0f;
        public bool autoFromVelocity = true;
        public float walkSpeed = 1.5f, runSpeed = 3f;   // m/s, game: MaxWalkSpeed 150 cm/s
        public float blendSpeed = 3f;                    // UE blend in 0.3 s / out 0.7-1 s

        // The sway is applied only while this camera renders (beginCameraRendering) and removed right after
        // (endCameraRendering), so gameplay code (mouse look, movement) never reads or accumulates it.
        Camera m_Cam;
        Vector3 m_OffsetPos; Quaternion m_OffsetRot = Quaternion.identity;
        Vector3 m_SavedPos; Quaternion m_SavedRot; bool m_Saved;
        Vector3 m_LastPos;

        void OnEnable()
        {
            m_Cam = GetComponent<Camera>();
            m_LastPos = transform.position;
            RenderPipelineManager.beginCameraRendering += OnBegin;
            RenderPipelineManager.endCameraRendering += OnEnd;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBegin;
            RenderPipelineManager.endCameraRendering -= OnEnd;
            RestoreIfSaved();
        }

        static float Noise(float t, float freq, float seed) => (Mathf.PerlinNoise(t * freq, seed) - 0.5f) * 2f;

        static void Eval(Shake s, float t, out Vector3 rotDeg, out Vector3 posM)
        {
            rotDeg = new Vector3(Noise(t, s.pitch.frequency, 11f) * s.pitch.amplitude,
                                 Noise(t, s.yaw.frequency, 23f) * s.yaw.amplitude,
                                 Noise(t, s.roll.frequency, 37f) * s.roll.amplitude);
            // UE X fwd / Y right / Z up -> Unity z / x / y, cm -> m
            posM = new Vector3(Noise(t, s.y.frequency, 53f) * s.y.amplitude,
                               Noise(t, s.z.frequency, 71f) * s.z.amplitude,
                               Noise(t, s.x.frequency, 89f) * s.x.amplitude) * 0.01f;
        }

        bool Active => Application.isPlaying || runInEditMode;

        void LateUpdate()
        {
            if (!Active) { m_OffsetPos = Vector3.zero; m_OffsetRot = Quaternion.identity; return; }
            float t = Application.isPlaying ? Time.time : (float)UnityEditorTime();
            float dt = Application.isPlaying ? Time.deltaTime : 1f / 60f;

            if (autoFromVelocity && Application.isPlaying)
            {
                float v = (transform.position - m_LastPos).magnitude / Mathf.Max(dt, 1e-4f);
                float target = v < 0.1f ? 0f : (v < (walkSpeed + runSpeed) * 0.5f ? 1f : 2f);
                moveState = Mathf.MoveTowards(moveState, target, blendSpeed * dt);
            }
            m_LastPos = transform.position;

            Eval(idle, t, out var r0, out var p0);
            Eval(walk, t, out var r1, out var p1);
            Eval(run, t, out var r2, out var p2);
            float w1 = Mathf.Clamp01(moveState) * (1f - Mathf.Clamp01(moveState - 1f));
            float w2 = Mathf.Clamp01(moveState - 1f);
            Vector3 r = (r0 + r1 * w1 + r2 * w2) * scale;
            m_OffsetPos = (p0 + p1 * w1 + p2 * w2) * scale;
            m_OffsetRot = Quaternion.Euler(r.x, r.y, r.z);
        }

        void OnBegin(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam != m_Cam || !Active) return;
            m_SavedPos = transform.localPosition; m_SavedRot = transform.localRotation; m_Saved = true;
            transform.localPosition = m_SavedPos + m_SavedRot * m_OffsetPos;
            transform.localRotation = m_SavedRot * m_OffsetRot;
        }

        void OnEnd(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam != m_Cam) return;
            RestoreIfSaved();
        }

        void RestoreIfSaved()
        {
            if (!m_Saved) return;
            transform.localPosition = m_SavedPos; transform.localRotation = m_SavedRot; m_Saved = false;
        }

        static double UnityEditorTime()
        {
#if UNITY_EDITOR
            return UnityEditor.EditorApplication.timeSinceStartup;
#else
            return Time.realtimeSinceStartup;
#endif
        }
    }
}

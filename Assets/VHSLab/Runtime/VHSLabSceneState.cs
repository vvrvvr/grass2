using UnityEngine;

namespace VHSLab
{
    /// Remembers what VHSLab/Setup changed in a scene, so VHSLab/Revert can put it back.
    [AddComponentMenu("")]
    public class VHSLabSceneState : MonoBehaviour
    {
        public bool recorded;
        public Material prevSkybox;
        public int prevAmbientMode;
        public float prevAmbientIntensity;
        public float prevReflectionIntensity;
        public bool prevFog;
        public Light[] disabledLights = new Light[0];
        public Camera camera;
        public float prevFov;
        public float prevNear;
    }
}

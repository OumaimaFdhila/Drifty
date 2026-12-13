using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Drifty
{
    public enum MobileQualityTier
    {
        Auto = 0,
        Low = 1,
        Medium = 2,
        High = 3
    }

    /// <summary>
    /// Automatically scales rendering, shaders, and post-processing based on device RAM
    /// so 2GB low-end phones run smoothly while mid/high-end devices get full visual quality.
    /// </summary>
    [DisallowMultipleComponent]
    public class MobileQualityManager : MonoBehaviour
    {
        private const string LowQualityShaderKeyword = "_DRIFTY_LOW_QUALITY";
        private const string QualityTierPrefsKey = "Drifty_QualityTier";

        [Header("Tier Selection")]
        [SerializeField] private MobileQualityTier qualityTier = MobileQualityTier.Auto;
        [Tooltip("Devices at or below this RAM (MB) use Low tier.")]
        [SerializeField] private int lowRamThresholdMb = 2560;
        [Tooltip("Devices at or below this RAM (MB) use Medium tier; above uses High.")]
        [SerializeField] private int mediumRamThresholdMb = 4608;

        [Header("Low Tier (2GB RAM Phones)")]
        [SerializeField] private float lowRenderScale = 0.75f;
        [SerializeField] private float lowShadowDistance = 25f;
        [SerializeField] private int lowTargetFps = 60;

        [Header("Medium Tier (3-4GB RAM Phones)")]
        [SerializeField] private float mediumRenderScale = 0.85f;
        [SerializeField] private float mediumShadowDistance = 40f;
        [SerializeField] private int mediumTargetFps = 60;

        [Header("High Tier (6GB+ Devices)")]
        [SerializeField] private float highRenderScale = 1.0f;
        [SerializeField] private float highShadowDistance = 60f;
        [SerializeField] private int highMsaaSamples = 2;
        [SerializeField] private int highTargetFps = 60;

        public static MobileQualityManager Instance { get; private set; }
        public MobileQualityTier SelectedTier => qualityTier;
        public MobileQualityTier ActiveTier { get; private set; } = MobileQualityTier.High;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(transform.root.gameObject);
            if (PlayerPrefs.HasKey(QualityTierPrefsKey))
            {
                int saved = Mathf.Clamp(PlayerPrefs.GetInt(QualityTierPrefsKey, 0), 0, 3);
                qualityTier = (MobileQualityTier)saved;
            }

            ApplyQualityTier(qualityTier, saveToPrefs: false);
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void OnDisable()
        {
            Shader.DisableKeyword(LowQualityShaderKeyword);
        }

        /// <summary>
        /// Applies the requested tier (or auto-detects from device RAM when set to Auto).
        /// </summary>
        public void ApplyQualityTier(MobileQualityTier requestedTier, bool saveToPrefs = true)
        {
            qualityTier = requestedTier;
            if (saveToPrefs)
            {
                PlayerPrefs.SetInt(QualityTierPrefsKey, (int)requestedTier);
                PlayerPrefs.Save();
            }

            ActiveTier = requestedTier == MobileQualityTier.Auto ? DetectDeviceTier() : requestedTier;

            QualitySettings.vSyncCount = 0;

            bool isLow = ActiveTier == MobileQualityTier.Low;
            if (isLow)
            {
                Shader.EnableKeyword(LowQualityShaderKeyword);
            }
            else
            {
                Shader.DisableKeyword(LowQualityShaderKeyword);
            }

            UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Camera mainCam = Camera.main;
            UniversalAdditionalCameraData camData = mainCam != null ? mainCam.GetUniversalAdditionalCameraData() : null;

            switch (ActiveTier)
            {
                case MobileQualityTier.Low:
                    Application.targetFrameRate = lowTargetFps;
                    if (urp != null)
                    {
                        urp.renderScale = lowRenderScale;
                        urp.supportsHDR = false;
                        urp.msaaSampleCount = 1;
                        urp.shadowDistance = lowShadowDistance;
                    }
                    if (camData != null)
                    {
                        camData.renderPostProcessing = false;
                    }
                    break;

                case MobileQualityTier.Medium:
                    Application.targetFrameRate = mediumTargetFps;
                    if (urp != null)
                    {
                        urp.renderScale = mediumRenderScale;
                        urp.supportsHDR = true;
                        urp.msaaSampleCount = 1;
                        urp.shadowDistance = mediumShadowDistance;
                    }
                    if (camData != null)
                    {
                        camData.renderPostProcessing = true;
                    }
                    break;

                case MobileQualityTier.High:
                default:
                    Application.targetFrameRate = highTargetFps;
                    if (urp != null)
                    {
                        urp.renderScale = highRenderScale;
                        urp.supportsHDR = true;
                        urp.msaaSampleCount = highMsaaSamples;
                        urp.shadowDistance = highShadowDistance;
                    }
                    if (camData != null)
                    {
                        camData.renderPostProcessing = true;
                    }
                    break;
            }
        }

        private MobileQualityTier DetectDeviceTier()
        {
            int ramMb = SystemInfo.systemMemorySize;
            if (ramMb > 0 && ramMb <= lowRamThresholdMb)
            {
                return MobileQualityTier.Low;
            }

            if (ramMb > 0 && ramMb <= mediumRamThresholdMb)
            {
                return MobileQualityTier.Medium;
            }

            return MobileQualityTier.High;
        }
    }
}

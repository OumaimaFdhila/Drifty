using UnityEngine;

namespace Drifty
{
    /// <summary>
    /// Mobile haptic vibration helper using Android's native VibrationEffect API (crisp short pulses)
    /// with graceful fallback and PlayerPrefs persistence. Safe and zero-GC on 2GB RAM phones.
    /// </summary>
    public static class HapticManager
    {
        private const string HapticsEnabledKey = "Drifty_HapticsEnabled";

        private static bool _loaded;
        private static bool _enabled = true;

#if UNITY_ANDROID && !UNITY_EDITOR
        private static AndroidJavaObject _vibrator;
        private static AndroidJavaClass _vibrationEffectClass;
        private static int _sdkInt = -1;
        private static bool _androidInitialized;
#endif

        public static bool IsEnabled
        {
            get
            {
                EnsureLoaded();
                return _enabled;
            }
        }

        public static void SetEnabled(bool enabled)
        {
            _loaded = true;
            _enabled = enabled;
            PlayerPrefs.SetInt(HapticsEnabledKey, enabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void Toggle()
        {
            SetEnabled(!IsEnabled);
        }

        /// <summary>
        /// Short crisp rumble pulse when entering or exiting the red-and-white racing curb.
        /// </summary>
        public static void VibrateCurbBump()
        {
            Vibrate(24, 110);
        }

        /// <summary>
        /// Punchy thud vibration when landing on the road after being airborne.
        /// Scales duration and intensity with air time.
        /// </summary>
        public static void VibrateLanding(float airTimeSeconds)
        {
            float t = Mathf.Clamp01((airTimeSeconds - 0.15f) / 0.85f);
            long ms = (long)Mathf.Lerp(38f, 80f, t);
            int amplitude = Mathf.RoundToInt(Mathf.Lerp(145f, 235f, t));
            Vibrate(ms, amplitude);
        }

        public static void Vibrate(long milliseconds, int amplitude = 128)
        {
            if (!IsEnabled || milliseconds <= 0)
            {
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                InitAndroidVibrator();
                if (_vibrator == null) return;

                if (_sdkInt >= 26 && _vibrationEffectClass != null)
                {
                    int clampedAmp = Mathf.Clamp(amplitude, 1, 255);
                    using (AndroidJavaObject effect = _vibrationEffectClass.CallStatic<AndroidJavaObject>("createOneShot", milliseconds, clampedAmp))
                    {
                        _vibrator.Call("vibrate", effect);
                    }
                }
                else
                {
                    _vibrator.Call("vibrate", milliseconds);
                }
            }
            catch
            {
                // Fallback reference also ensures Unity injects android.permission.VIBRATE into AndroidManifest.xml
                Handheld.Vibrate();
            }
#elif UNITY_IOS && !UNITY_EDITOR
            Handheld.Vibrate();
#endif
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            _enabled = PlayerPrefs.GetInt(HapticsEnabledKey, 1) == 1;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static void InitAndroidVibrator()
        {
            if (_androidInitialized) return;
            _androidInitialized = true;

            try
            {
                using (AndroidJavaClass version = new AndroidJavaClass("android.os.Build$VERSION"))
                {
                    _sdkInt = version.GetStatic<int>("SDK_INT");
                }

                using (AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (AndroidJavaObject activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    if (activity != null)
                    {
                        _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                    }
                }

                if (_sdkInt >= 26)
                {
                    _vibrationEffectClass = new AndroidJavaClass("android.os.VibrationEffect");
                }
            }
            catch
            {
                _vibrator = null;
            }
        }
#endif
    }
}

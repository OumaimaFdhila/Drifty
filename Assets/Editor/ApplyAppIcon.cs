#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

namespace Drifty.Editor
{
    public static class ApplyAppIcon
    {
        [MenuItem("Drifty/Apply App Icon")]
        public static void ApplyIcon()
        {
            Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UI/Sprites/DriftyAppIcon.png");
            if (icon == null)
            {
                Debug.LogError("[Drifty] Could not load Assets/UI/Sprites/DriftyAppIcon.png");
                return;
            }

            // 1. Default icon (all platforms)
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);

            // 2. Android Adaptive Icons (API 26+ — background + foreground layers)
            PlatformIcon[] adaptiveIcons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, AndroidPlatformIconKind.Adaptive);
            for (int i = 0; i < adaptiveIcons.Length; i++)
            {
                adaptiveIcons[i].SetTexture(icon, 0); // Background
                adaptiveIcons[i].SetTexture(icon, 1); // Foreground
            }
            PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, AndroidPlatformIconKind.Adaptive, adaptiveIcons);

            AssetDatabase.SaveAssets();
            Debug.Log("[Drifty] Applied DriftyAppIcon.png to Default + Android Adaptive icon slots!");
        }
    }
}
#endif

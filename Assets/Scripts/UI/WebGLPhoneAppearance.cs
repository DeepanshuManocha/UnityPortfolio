using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

/// <summary>Configures the WebGL page once. CSS handles rotation and viewport changes.</summary>
[DisallowMultipleComponent]
public sealed class WebGLPhoneAppearance : MonoBehaviour
{
    private enum PromptStyle { Minimal = 0, SoftFade = 1 }

    [Tooltip("Phone portrait layout. Landscape margins always stay black.")]
    [SerializeField] private PromptStyle rotationPrompt;

    [Tooltip("Soft Fade only. Darkens the wall below the room from the original fade (0) to black (100).")]
    [SerializeField, Range(0, 100)] private int portraitDarkness;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")]
    private static extern void PortfolioSetPhoneAppearance(int softFade, float darkness);

    private void Awake()
    {
        PortfolioSetPhoneAppearance(rotationPrompt == PromptStyle.SoftFade ? 1 : 0,
            Mathf.Clamp01(portraitDarkness / 100f));
    }
#endif
}

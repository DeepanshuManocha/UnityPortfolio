using UnityEngine;
using UnityEngine.Serialization;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

/// <summary>Configures the WebGL page once. CSS handles rotation and viewport changes.</summary>
[DisallowMultipleComponent]
public sealed class WebGLPhoneAppearance : MonoBehaviour
{
    private enum PromptStyle { Minimal = 0, SoftFade = 1 }

    [Tooltip("Portrait rotation prompt and landscape background on phones and tablets.")]
    [SerializeField] private PromptStyle rotationPrompt;

    [Tooltip("Soft Fade only. Darkens the wall behind the rotation prompt without dimming the icon or text.")]
    [SerializeField, Range(0, 100)] private int portraitTopDarkness = 60;

    [Tooltip("Soft Fade only. Darkens the area below the room without dimming the navigation buttons.")]
    [FormerlySerializedAs("portraitDarkness")]
    [SerializeField, Range(0, 100)] private int portraitBottomDarkness = 60;

    [Tooltip("Darkens the landscape margins on phones and tablets. 0 shows the full theme, 100 is black.")]
    [SerializeField, Range(0, 100)] private int landscapeDarkness = 87;

#if UNITY_EDITOR
    private void OnValidate()
    {
        portraitTopDarkness = Mathf.Clamp(portraitTopDarkness, 0, 100);
        portraitBottomDarkness = Mathf.Clamp(portraitBottomDarkness, 0, 100);
        landscapeDarkness = Mathf.Clamp(landscapeDarkness, 0, 100);
    }
#elif UNITY_WEBGL
    [DllImport("__Internal")]
    private static extern void PortfolioSetPhoneAppearance(int softFade, float portraitTop, float portraitBottom, float landscape);

    private void Awake()
    {
        PortfolioSetPhoneAppearance(rotationPrompt == PromptStyle.SoftFade ? 1 : 0,
            Mathf.Clamp01(portraitTopDarkness / 100f), Mathf.Clamp01(portraitBottomDarkness / 100f),
            Mathf.Clamp01(landscapeDarkness / 100f));
    }
#endif
}

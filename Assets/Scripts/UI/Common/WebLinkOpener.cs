using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

public enum WebLinkMode
{
    NewTab,
    SameWindow,
    Download
}

/// <summary>Web gestures are validated in the page. Keyboard submission is a separate action.</summary>
public static class WebLinkOpener
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void PortfolioInstallLinks();
    [DllImport("__Internal")] private static extern void PortfolioSetTextLinkHidden(int hidden);
    [DllImport("__Internal")] private static extern void PortfolioCancelLink();
    [DllImport("__Internal")] private static extern void PortfolioSubmitLink(string url, string fileName, int mode);
    [DllImport("__Internal")] private static extern void PortfolioArmLink(string url, string fileName, int mode,
        float x, float y, float left, float bottom, float right, float top);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        PortfolioInstallLinks();
        // Keep the HTML shortcut clear of the expanded media viewer's Back button.
        UIModalTracker.AnyOpenChanged += open => PortfolioSetTextLinkHidden(open ? 1 : 0);
    }

    private static readonly Vector3[] Corners = new Vector3[4];

    public static void ArmOnPointerDown(string url, WebLinkMode mode, RectTransform target,
        UnityEngine.EventSystems.PointerEventData pointer)
    {
        if (string.IsNullOrEmpty(url) || !target || Screen.width <= 0 || Screen.height <= 0) return;
        UIButtonHover.GetHitCorners(target, Corners);
        Camera camera = pointer.pressEventCamera;
        Vector2 min = RectTransformUtility.WorldToScreenPoint(camera, Corners[0]);
        Vector2 max = RectTransformUtility.WorldToScreenPoint(camera, Corners[2]);
        Vector2 press = pointer.pressPosition;
        PortfolioArmLink(url, GetFileName(url), (int)mode, press.x / Screen.width, press.y / Screen.height,
            min.x / Screen.width, min.y / Screen.height, max.x / Screen.width, max.y / Screen.height);
    }
#endif

    public static void CancelPress()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        PortfolioCancelLink();
#endif
    }

    public static void Open(string url, WebLinkMode mode)
    {
        if (string.IsNullOrEmpty(url)) return;
#if UNITY_WEBGL && !UNITY_EDITOR
        PortfolioSubmitLink(url, GetFileName(url), (int)mode);
#else
        Application.OpenURL(url);
#endif
    }

    private static string GetFileName(string url)
    {
        int queryStart = url.IndexOf('?');
        string path = queryStart >= 0 ? url.Substring(0, queryStart) : url;
        int slash = path.LastIndexOf('/');
        return slash >= 0 ? path.Substring(slash + 1) : path;
    }
}

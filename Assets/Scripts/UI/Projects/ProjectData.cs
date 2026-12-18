using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class ProjectMedia
{
    [Tooltip("The picture, or the poster frame for a video.")]
    [SerializeField] private Sprite image;
    // Filled only on WebGL build copies. The Inspector and Editor previews use the original sprite.
    [SerializeField, HideInInspector] private string streamedPhoto;
    [SerializeField, HideInInspector] private Vector2Int streamedSize;
    [Tooltip("Optional. A video file inside StreamingAssets (e.g. \"Projects/rsn-trailer.mp4\") or a full URL.")]
    [SerializeField] private string videoPath;

    public Sprite Image => image;
    public string VideoPath => videoPath;
    public bool IsVideo => !string.IsNullOrEmpty(videoPath);
    internal bool IsStreamedPhoto => image == null && !IsVideo && !string.IsNullOrEmpty(streamedPhoto);
    internal Vector2 ImageSize => image != null ? image.rect.size : (Vector2)streamedSize;

    internal string PhotoUrl(bool thumbnail)
    {
        string file = thumbnail ? streamedPhoto.Replace(".jpg", "-thumb.jpg") : streamedPhoto;
        string url = Application.streamingAssetsPath + "/" + file;
#if UNITY_EDITOR || UNITY_STANDALONE
        return new Uri(url).AbsoluteUri;
#else
        return url;
#endif
    }

    /// <summary>Playable URL: a full URL as-is, otherwise the path inside StreamingAssets.</summary>
    public string VideoUrl => !IsVideo || videoPath.Contains("://")
        ? videoPath
        : Application.streamingAssetsPath + "/" + videoPath.TrimStart('/');
}

[Serializable]
public class ProjectExternalLink
{
    [Tooltip("Button text, e.g. Read Lianhe Zaobao or View Instagram post.")]
    [SerializeField] private string label;
    [Tooltip("Public HTTPS article, project or post URL. Leave empty to hide the button.")]
    [SerializeField] private string url;

    public string Label => label?.Trim();

    public bool TryGetUrl(out string address)
    {
        address = null;
        if (string.IsNullOrWhiteSpace(label) || !Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host) || uri.UserInfo.Length != 0)
            return false;

        address = uri.AbsoluteUri;
        return true;
    }
}

/// <summary>One project: the card in the Projects section and the content of its detail view.</summary>
[CreateAssetMenu(
    fileName = "Project",
    menuName = "Portfolio/Projects/Project")]
public class ProjectData : ScriptableObject
{
    [Tooltip("Keep the project in the data but don't show it in the Projects section.")]
    [SerializeField] private bool isHidden;
    [SerializeField] private string title;
    [SerializeField, TextArea(1, 3)] private string shortDescription;
    [Header("Cover gallery")]
    [SerializeField] private string roleTitle;
    [SerializeField] private string organization;
    [UnityEngine.Serialization.FormerlySerializedAs("thumbnail")]
    [Tooltip("Select a project photo or video poster. WebGL exports small previews from project photo sheets.")]
    [SerializeField] private Sprite coverImage;
    [Tooltip("Crop inside the sprite, measured from the bottom left. For the full image use X 0, Y 0, W 1, H 1.")]
    [SerializeField] private Rect coverRegion = new(0f, 0f, 1f, 1f);
    [SerializeField, HideInInspector] private string streamedCover;
    [SerializeField] private Color outlineColor = new(0.098f, 0.251f, 0.4f, 0.698f);

    [Header("Filtering")]
    [SerializeField] private List<ProjectCategory> categories = new();

    [Header("Tags")]
    [SerializeField] private List<UILabelChip> tags = new();

    [Header("Details")]
    [Tooltip("Describe the project and its results. Use <b>...</b> for key facts.")]
    [SerializeField, TextArea(3, 8)] private string about;
    [Tooltip("Describe your contribution. Use <b>...</b> to emphasise your role.")]
    [SerializeField, TextArea(3, 8)] private string role;
    [Header("Links, media and tech stack")]
    [SerializeField] private List<ProjectExternalLink> externalLinks = new();
    [Tooltip("The first item is the large hero. The Media strip only appears when there's more than one.")]
    [SerializeField] private List<ProjectMedia> media = new();
    [SerializeField] private List<TechStackItem> techStack = new();

    public bool IsHidden => isHidden;
    public string Title => title;
    public string ShortDescription => shortDescription;
    public Sprite Thumbnail => coverImage;
    public Sprite CoverImage => coverImage;
    public string StreamedCover => streamedCover;
    public Rect CoverRegion
    {
        get
        {
            var r = Rect.MinMaxRect(Mathf.Clamp01(coverRegion.xMin), Mathf.Clamp01(coverRegion.yMin),
                Mathf.Clamp01(coverRegion.xMax), Mathf.Clamp01(coverRegion.yMax));
            return r.width > 0f && r.height > 0f ? r : new Rect(0f, 0f, 1f, 1f);
        }
    }
    public string RoleTitle => roleTitle;
    public string Organization => organization;
    public Color OutlineColor => outlineColor;
    public IReadOnlyList<ProjectCategory> Categories => categories;
    public IReadOnlyList<UILabelChip> Tags => tags;
    public string About => about;
    public string Role => role;
    public IReadOnlyList<ProjectExternalLink> ExternalLinks => externalLinks;
    public IReadOnlyList<ProjectMedia> Media => media;
    public IReadOnlyList<TechStackItem> TechStack => techStack;

    public bool IsInCategory(ProjectCategory category)
    {
        return category == null || categories.Contains(category);
    }
}

using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

/// <summary>
/// One visible photo, owned by the hero, a pooled thumbnail or a card. Only downloaded assets belong to
/// the slot. Inspector sprites and video posters remain owned by the project.
/// </summary>
internal sealed class ProjectPhotoSlot
{
    private ProjectMedia _bound;
    private string _coverFile;
    private UnityWebRequest _request;
    private Sprite _sprite;
    private TMP_Text _status;
    private int _version;

    public void Bind(MonoBehaviour owner, Image image, AspectRatioFitter fitter, ProjectMedia media, bool thumbnail)
    {
        // Selecting a new hero also rebinds every thumbnail on the current page.
        if (image == null || (_bound != null && _bound == media)) return;

        Release(image);
        UIBinding.SetSprite(image, media?.Image, fitter);
        if (!Application.isPlaying || !owner.isActiveAndEnabled || media?.IsStreamedPhoto != true) return;

        _bound = media;
        Vector2 size = media.ImageSize;
        if (fitter != null && size.x > 0f && size.y > 0f)
            fitter.aspectRatio = size.x / size.y;
        owner.StartCoroutine(Load(owner, image, fitter, thumbnail, _version));
    }

    public void BindCover(MonoBehaviour owner, ProjectCoverGraphic cover, ProjectData project)
    {
        if (cover == null || (_coverFile != null && project != null && _coverFile == project.StreamedCover)) return;

        Release(cover);
        if (project == null)
        {
            cover.SetCover(null);
            return;
        }

        cover.SetCover(project.CoverImage, project.CoverRegion);
        if (!Application.isPlaying || !owner.isActiveAndEnabled || string.IsNullOrEmpty(project.StreamedCover)) return;

        _coverFile = project.StreamedCover;
        owner.StartCoroutine(Load(owner, cover, null, false, _version));
    }

    public void Release(Graphic target)
    {
        ++_version;
        _bound = null;
        _coverFile = null;
        if (_request != null)
        {
            _request.Abort();
            _request.Dispose();
            _request = null;
        }
        if (_status != null) _status.gameObject.SetActive(false);
        if (_sprite == null) return;
        if (target is Image image && image != null && image.sprite == _sprite) UIBinding.SetSprite(image, null);
        if (target is ProjectCoverGraphic cover && cover != null) cover.SetCover(null);
        Object.Destroy(_sprite.texture);
        Object.Destroy(_sprite);
        _sprite = null;
    }

    private IEnumerator Load(MonoBehaviour owner, Graphic target, AspectRatioFitter fitter, bool thumbnail, int version)
    {
        // Reactivated pool entries receive OnEnable before Bind. Let the current project win.
        yield return null;
        if (_version != version || target == null) yield break;

        var image = target as Image;
        var cover = target as ProjectCoverGraphic;
        string url = cover != null ? Application.streamingAssetsPath + "/" + _coverFile : _bound.PhotoUrl(thumbnail);
        var settings = DownloadedTextureParams.Default;
        settings.readable = false;
        settings.mipmapChain = cover != null; // The in-world monitor can be viewed from a distance.
        _request = UnityWebRequestTexture.GetTexture(url, settings);
        _request.timeout = 20;
        var operation = _request.SendWebRequest();
        if (cover != null) yield return operation; // Keep the existing titles readable without a loading label.
        float showAt = Time.unscaledTime + 0.25f;
        while (_version == version && !operation.isDone)
        {
            if (image != null && Time.unscaledTime >= showAt)
            {
                ShowStatus(owner, image, thumbnail, "Loading...");
                showAt = float.PositiveInfinity;
            }
            yield return null;
        }
        if (_version != version) yield break;

        Texture2D texture = _request.result == UnityWebRequest.Result.Success
            ? DownloadHandlerTexture.GetContent(_request) : null;
        _request.Dispose();
        _request = null;
        if (texture == null || target == null)
        {
            _bound = null; // A new selection retries a failed request.
            _coverFile = null;
            if (texture != null) Object.Destroy(texture);
            if (image != null) ShowStatus(owner, image, thumbnail, thumbnail ? "Unavailable" : "Image unavailable");
            yield break;
        }

        if (_status != null) _status.gameObject.SetActive(false);
        texture.wrapMode = TextureWrapMode.Clamp;
        _sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
            new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        if (cover != null) cover.SetCover(_sprite);
        else UIBinding.SetSprite(image, _sprite, fitter);
    }

    private void ShowStatus(MonoBehaviour owner, Image image, bool thumbnail, string message)
    {
        if (_status == null)
        {
            var sample = owner.GetComponentInChildren<TMP_Text>(true);
            var label = new GameObject("Photo status", typeof(RectTransform));
            label.layer = image.gameObject.layer;
            label.transform.SetParent(image.transform, false);
            _status = label.AddComponent<TextMeshProUGUI>();
            if (sample != null) _status.font = sample.font;
            _status.raycastTarget = false;
            _status.alignment = TextAlignmentOptions.Center;
            _status.enableAutoSizing = true;
            _status.fontSizeMin = 10f;
            _status.fontSizeMax = thumbnail ? 17f : 26f;
            _status.color = new Color(0.72f, 0.82f, 1f);
            var rect = _status.rectTransform;
            rect.anchorMin = rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.anchorMax = Vector2.one;
        }
        _status.text = message;
        _status.gameObject.SetActive(true);
    }
}

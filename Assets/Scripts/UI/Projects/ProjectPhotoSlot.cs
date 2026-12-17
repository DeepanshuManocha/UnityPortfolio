using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

/// <summary>
/// One visible photo, owned by the hero or a pooled thumbnail. Only downloaded assets belong to
/// the slot. Inspector sprites and video posters remain owned by the project.
/// </summary>
internal sealed class ProjectPhotoSlot
{
    private ProjectMedia _bound;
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

    public void Release(Image image)
    {
        ++_version;
        _bound = null;
        if (_request != null)
        {
            _request.Abort();
            _request.Dispose();
            _request = null;
        }
        if (_status != null) _status.gameObject.SetActive(false);
        if (_sprite == null) return;
        if (image != null && image.sprite == _sprite) UIBinding.SetSprite(image, null);
        Object.Destroy(_sprite.texture);
        Object.Destroy(_sprite);
        _sprite = null;
    }

    private IEnumerator Load(MonoBehaviour owner, Image image, AspectRatioFitter fitter, bool thumbnail, int version)
    {
        // Reactivated pool entries receive OnEnable before Bind. Let the current project win.
        yield return null;
        if (_version != version) yield break;

        var settings = DownloadedTextureParams.Default;
        settings.readable = false;
        settings.mipmapChain = false;
        _request = UnityWebRequestTexture.GetTexture(_bound.PhotoUrl(thumbnail), settings);
        _request.timeout = 20;
        var operation = _request.SendWebRequest();
        float showAt = Time.unscaledTime + 0.25f;
        while (_version == version && !operation.isDone)
        {
            if (Time.unscaledTime >= showAt)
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
        if (texture == null)
        {
            _bound = null; // A new selection retries a failed request.
            ShowStatus(owner, image, thumbnail, thumbnail ? "Unavailable" : "Image unavailable");
            yield break;
        }

        if (_status != null) _status.gameObject.SetActive(false);
        texture.wrapMode = TextureWrapMode.Clamp;
        _sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
            new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        UIBinding.SetSprite(image, _sprite, fitter);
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

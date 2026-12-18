using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// Shows one <see cref="ProjectMedia"/>. For videos (streamed from StreamingAssets into a RenderTexture):
/// shows the item's image as the poster, or the first frame from the <see cref="VideoPosterCache"/> when there
/// is none. Progress is sampled only while the controls are visible during playback.
/// </summary>
[DisallowMultipleComponent]
public class ProjectMediaViewer : MonoBehaviour, IPointerEnterHandler, IPointerMoveHandler,
    IPointerExitHandler, IPointerDownHandler
{
    [SerializeField] private AspectRatioFitter frameFitter;
    [SerializeField] private Image image;
    [Tooltip("Keeps the entire image visible, including the edges of wide screenshots.")]
    [SerializeField] private AspectRatioFitter imageFitter;

    [Header("Video")]
    [SerializeField] private VideoPlayer videoPlayer;
    [Tooltip("Shows the playing video, or the first-frame poster before playback.")]
    [SerializeField] private RawImage videoSurface;
    [SerializeField] private AspectRatioFitter videoFitter;
    [SerializeField] private Vector2Int videoResolution = new(1280, 720);
    [Tooltip("Optional. Provides first-frame posters for videos without an image.")]
    [SerializeField] private VideoPosterCache posterCache;

    [Header("Video Controls")]
    [Tooltip("Large centred button, shown while the video isn't playing.")]
    [SerializeField] private Button playButton;
    [Tooltip("Bar with play/pause, seek and time. Only shown for videos.")]
    [SerializeField] private GameObject controlsRoot;
    [Tooltip("Seconds of inactivity before the playback controls fade out.")]
    [SerializeField, Min(0.5f)] private float controlsHideDelay = 2.5f;
    [SerializeField] private Button playPauseButton;
    [SerializeField] private GameObject playIcon;
    [SerializeField] private GameObject pauseIcon;
    [SerializeField] private Slider seekSlider;
    [Tooltip("Optional. Stops playback progress overwriting the slider while it's dragged.")]
    [SerializeField] private UIPointerHoldState seekHold;
    [SerializeField] private TMP_Text timeText;
    [Tooltip("Safety net: resume progress updates if the player never reports the seek as finished.")]
    [SerializeField, Min(0.1f)] private float seekTimeout = 1.5f;

    private RenderTexture _renderTexture;
    private readonly ProjectPhotoSlot _photo = new();
    private ProjectMedia _media;
    private Action<VideoPoster> _applyPoster;
    private bool _playWhenPrepared;
    private TMP_Text _videoStatus;
    private float _pendingSeek = -1f;
    private bool _isSeeking;
    private float _seekStartTime;
    private int _shownSecond = -1;
    private int _shownLength = -1;
    private const float ProgressInterval = 0.125f;
    private CanvasGroup _controls;
    private Tween _controlsFade;
    private float _hideAt;

    internal event Action FrameChanged;
    internal float FrameAspect => frameFitter != null ? frameFitter.aspectRatio : 1f;

    public ProjectMedia Media => _media;
    public bool IsPlaying => videoPlayer != null && videoPlayer.isPlaying;

    private bool CanPlayVideo => _media != null && _media.IsVideo && videoPlayer != null && videoSurface != null;

    private void Awake()
    {
        _applyPoster = ApplyRequestedPoster;
        if (controlsRoot != null && !controlsRoot.TryGetComponent(out _controls))
            _controls = controlsRoot.AddComponent<CanvasGroup>();

        UIButtonHover.Attach(playButton);
        UIButtonHover.Attach(playPauseButton);
        if (playButton != null)
            playButton.onClick.AddListener(Play);
        if (playPauseButton != null)
            playPauseButton.onClick.AddListener(TogglePlayPause);
        if (seekSlider != null)
            seekSlider.onValueChanged.AddListener(PreviewSeek);
        if (seekHold != null)
            seekHold.Released += CommitSeek;

        if (videoPlayer != null)
        {
            videoPlayer.playOnAwake = false;
            videoPlayer.prepareCompleted += HandlePrepared;
            videoPlayer.seekCompleted += HandleSeekCompleted;
            videoPlayer.loopPointReached += HandleLoopPointReached;
            videoPlayer.errorReceived += HandleVideoError;
        }
    }

    private void OnEnable()
    {
        if (_media?.IsStreamedPhoto == true)
            _photo.Bind(this, image, imageFitter, _media, thumbnail: false);
    }

    private void OnDisable()
    {
        _photo.Release(image);
        StopVideo();
    }

    private void OnDestroy()
    {
        if (playButton != null)
            playButton.onClick.RemoveListener(Play);
        if (playPauseButton != null)
            playPauseButton.onClick.RemoveListener(TogglePlayPause);
        if (seekSlider != null)
            seekSlider.onValueChanged.RemoveListener(PreviewSeek);
        if (seekHold != null)
            seekHold.Released -= CommitSeek;

        if (videoPlayer != null)
        {
            videoPlayer.prepareCompleted -= HandlePrepared;
            videoPlayer.seekCompleted -= HandleSeekCompleted;
            videoPlayer.loopPointReached -= HandleLoopPointReached;
            videoPlayer.errorReceived -= HandleVideoError;
        }

        if (_renderTexture != null)
        {
            _renderTexture.Release();
            Destroy(_renderTexture);
        }
    }

    public void OnPointerEnter(PointerEventData data)
    {
        if (!UIButtonHover.IsTouch(data)) RevealControls();
    }

    public void OnPointerMove(PointerEventData data)
    {
        if (!UIButtonHover.IsTouch(data)) RevealControls();
    }

    public void OnPointerDown(PointerEventData data)
    {
        // The first tap hits the video itself. It cannot also seek on the revealed slider.
        if (data.button == PointerEventData.InputButton.Left) RevealControls();
    }

    public void OnPointerExit(PointerEventData data)
    {
        if (!UIButtonHover.IsTouch(data) && IsPlaying && !HoldingSeek)
            SetControlsVisible(false);
    }

    private bool HoldingSeek => seekHold != null && seekHold.IsHeld;

    private void RevealControls()
    {
        // Movement extends a deadline without restarting an animation or scheduling another timer.
        _hideAt = Time.unscaledTime + controlsHideDelay;
        if (_controls != null && !_controls.blocksRaycasts && IsPlaying)
            SetControlsVisible(true);
    }

    private void SetControlsVisible(bool visible, bool immediate = false)
    {
        if (_controls == null) return;

        CancelInvoke(nameof(TickControls));
        if (visible)
        {
            UIBinding.SetActive(controlsRoot, true);
            RefreshProgress();
            if (IsPlaying)
            {
                _hideAt = Time.unscaledTime + controlsHideDelay;
                InvokeRepeating(nameof(TickControls), ProgressInterval, ProgressInterval);
            }
        }

        _controls.interactable = _controls.blocksRaycasts = visible;
        _controlsFade?.Kill();
        if (immediate)
        {
            _controls.alpha = visible ? 1f : 0f;
            UIBinding.SetActive(controlsRoot, visible);
            return;
        }

        _controlsFade = _controls.DOFade(visible ? 1f : 0f, 0.16f).SetUpdate(true);
    }

    private void TickControls()
    {
        if (HoldingSeek)
        {
            _hideAt = Time.unscaledTime + controlsHideDelay;
            return;
        }
        if (Time.unscaledTime >= _hideAt)
        {
            SetControlsVisible(false);
            return;
        }
        RefreshProgress();
    }

    private void RefreshProgress()
    {
        if (!CanPlayVideo || !videoPlayer.isPrepared) return;

        if (_isSeeking && Time.unscaledTime - _seekStartTime > seekTimeout)
            _isSeeking = false;

        // While dragging, or until the player catches up with a seek, its time is stale: leave the slider alone.
        if (_isSeeking || HoldingSeek || _pendingSeek >= 0f)
            return;

        double length = videoPlayer.length;
        double time = videoPlayer.time;
        if (seekSlider != null && length > 0)
            seekSlider.SetValueWithoutNotify((float)(time / length));

        RefreshTimeText(time, length);
    }

    // Inline media starts level with About Project. The enlarged viewer centers
    // the same frame and gives the transport bar its full width back.
    internal void SetPresentation(RectTransform inlineExpandButton)
    {
        var frame = (RectTransform)transform;
        frame.pivot = inlineExpandButton != null ? new Vector2(.5f, 1f) : new Vector2(.5f, .5f);
        if (controlsRoot == null) return;
        var bar = (RectTransform)controlsRoot.transform;
        float rightEdge = inlineExpandButton != null ? inlineExpandButton.offsetMin.x : 0f;
        bar.offsetMax = new Vector2(rightEdge - bar.offsetMin.x, bar.offsetMax.y);
    }

    public void Show(ProjectMedia media)
    {
        StopVideo();
        _media = media;
        // The original scene and thumbnail prefab use EnvelopeParent, which crops wide screenshots.
        if (imageFitter != null) imageFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        if (videoFitter != null) videoFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        if (image != null) image.preserveAspect = true;
        _photo.Bind(this, image, imageFitter, media, thumbnail: false);
        if (frameFitter != null)
        {
            Vector2 size = media?.ImageSize ?? Vector2.zero;
            SetFrameAspect(size.x > 0f && size.y > 0f
                ? size.x / size.y
                : videoResolution.x / (float)Mathf.Max(1, videoResolution.y));
        }

        bool isVideo = CanPlayVideo;
        // Keep the poster clean until playback starts, including the authored preview.
        UIBinding.SetActive(controlsRoot, false);
        RefreshPlayState();

        if (Application.isPlaying && isVideo && media.Image == null)
            ShowPoster();
    }

    public void TogglePlayPause()
    {
        if (IsPlaying)
            Pause();
        else
            Play();
    }

    public void Play()
    {
        if (!CanPlayVideo || _playWhenPrepared)
            return;

        HideStatus();
        if (!videoPlayer.isPrepared)
        {
            Prepare();
            return;
        }

        videoSurface.texture = _renderTexture;
        if (videoPlayer.height > 0)
            SetVideoAspect(VideoPoster.GetDisplayAspect(videoPlayer));
        if (image != null) image.enabled = false;
        videoSurface.enabled = true;
        videoSurface.raycastTarget = true;
        videoPlayer.Play();
        RefreshPlayState();
        SetControlsVisible(true);
    }

    public void Pause()
    {
        if (videoPlayer == null || !videoPlayer.isPlaying)
            return;

        videoPlayer.Pause();
        RefreshPlayState();
        SetControlsVisible(true);
    }

    private void PreviewSeek(float value)
    {
        if (!CanPlayVideo || !videoPlayer.isPrepared || videoPlayer.length <= 0) return;

        // The slider can get pointer-down before its hold component. Defer that
        // first change until the event has finished. Keyboard changes also land here.
        if (_pendingSeek < 0f && !HoldingSeek) Invoke(nameof(CommitSeek), 0f);
        _pendingSeek = value;
        RefreshTimeText(value * videoPlayer.length, videoPlayer.length);
    }

    private void CommitSeek()
    {
        if (HoldingSeek || _pendingSeek < 0f) return;
        float value = _pendingSeek;
        _pendingSeek = -1f;
        Seek(value);
    }

    /// <param name="normalizedTime">0 = start, 1 = end.</param>
    public void Seek(float normalizedTime)
    {
        if (!CanPlayVideo || !videoPlayer.isPrepared || videoPlayer.length <= 0)
            return;

        double target = Mathf.Clamp01(normalizedTime) * videoPlayer.length;
        _isSeeking = true;
        _seekStartTime = Time.unscaledTime;
        _hideAt = _seekStartTime + controlsHideDelay;
        videoPlayer.time = target;
        RefreshTimeText(target, videoPlayer.length);

        // A paused player only shows the new frame once it renders one; swap the poster for the video surface.
        videoSurface.texture = _renderTexture;
    }

    public void StopVideo()
    {
        CancelInvoke(nameof(CommitSeek));
        _pendingSeek = -1f;
        SetControlsVisible(false, immediate: true);
        bool preparing = _playWhenPrepared;
        EndPreparation();
        _isSeeking = false;

        if (videoPlayer != null && (preparing || videoPlayer.isPlaying || videoPlayer.isPrepared))
            videoPlayer.Stop();
        if (videoSurface != null)
        {
            videoSurface.raycastTarget = false;
            videoSurface.enabled = false;
        }
        if (image != null) image.enabled = image.sprite != null;

        if (seekSlider != null)
        {
            seekSlider.SetValueWithoutNotify(0f);
            seekSlider.interactable = false;
        }

        _shownSecond = -1;
        _shownLength = -1;
        RefreshTimeText(0, 0);
        RefreshPlayState();
    }

    private void Prepare()
    {
        EnsureRenderTexture();
        _playWhenPrepared = true;
        videoPlayer.source = VideoSource.Url;
        videoPlayer.url = _media.VideoUrl;
        videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        // The UI fitter restores the source aspect. Avoid adding black bars inside the texture too.
        videoPlayer.aspectRatio = VideoAspectRatio.Stretch;
        videoPlayer.targetTexture = _renderTexture;
        RefreshPlayState();
        Invoke(nameof(ShowLoading), 0.25f);
        Invoke(nameof(PrepareTimedOut), 20f);
        videoPlayer.Prepare();
    }

    private void HandlePrepared(VideoPlayer player)
    {
        if (!_playWhenPrepared || !CanPlayVideo) return;
        EndPreparation();
        if (seekSlider != null)
            seekSlider.interactable = player.length > 0;
        Play();
    }

    private void EndPreparation()
    {
        _playWhenPrepared = false;
        CancelInvoke(nameof(ShowLoading));
        CancelInvoke(nameof(PrepareTimedOut));
        HideStatus();
    }

    private void ShowLoading()
    {
        if (_playWhenPrepared) ShowStatus("Loading video...", false);
    }

    private void PrepareTimedOut()
    {
        if (_playWhenPrepared) HandleVideoError(videoPlayer, "Timed out while loading");
    }

    private void HandleSeekCompleted(VideoPlayer player)
    {
        _isSeeking = false;
    }

    private void HandleLoopPointReached(VideoPlayer player)
    {
        if (!player.isLooping)
        {
            RefreshPlayState();
            SetControlsVisible(true);
        }
    }

    private void HandleVideoError(VideoPlayer player, string message)
    {
        if (!CanPlayVideo || (!_playWhenPrepared && !videoSurface.enabled)) return;
        Debug.LogWarning($"{nameof(ProjectMediaViewer)}: video error '{message}' for URL {player.url}", this);
        StopVideo();
        ShowStatus("Video unavailable. Tap play to retry.", true);
    }

    private void HideStatus()
    {
        if (_videoStatus != null) _videoStatus.transform.parent.gameObject.SetActive(false);
    }

    // Allocate only on a slow or failed load. The normal Play button acts as Retry.
    private void ShowStatus(string message, bool failed)
    {
        if (_videoStatus == null)
        {
            var panel = new GameObject("Video status", typeof(RectTransform), typeof(Image));
            panel.layer = gameObject.layer;
            panel.transform.SetParent(transform, false);
            var background = panel.GetComponent<Image>();
            background.raycastTarget = false;
            background.color = new Color(0.03f, 0.06f, 0.15f, 0.95f);

            var label = new GameObject("Message", typeof(RectTransform));
            label.layer = gameObject.layer;
            label.transform.SetParent(panel.transform, false);
            _videoStatus = label.AddComponent<TextMeshProUGUI>();
            if (timeText != null) _videoStatus.font = timeText.font;
            _videoStatus.alignment = TextAlignmentOptions.Center;
            _videoStatus.raycastTarget = false;
            _videoStatus.enableAutoSizing = true;
            _videoStatus.fontSizeMin = 13f;
            _videoStatus.fontSizeMax = 24f;
            var textRect = _videoStatus.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.sizeDelta = new Vector2(-24f, -8f);
        }
        var rect = (RectTransform)_videoStatus.transform.parent;
        rect.sizeDelta = new Vector2(Mathf.Min(((RectTransform)transform).rect.width * 0.94f,
            failed ? 470f : 230f), 56f);
        rect.anchoredPosition = new Vector2(0f, failed ? 100f : 0f);
        _videoStatus.text = message;
        rect.gameObject.SetActive(true);
    }

    private void ShowPoster()
    {
        if (posterCache == null)
            return;

        if (posterCache.TryGet(_media.VideoUrl, out VideoPoster poster))
            ApplyPoster(poster);
        else
            posterCache.Request(_media.VideoUrl, _applyPoster);
    }

    private void ApplyRequestedPoster(VideoPoster poster)
    {
        // Ignore captures that finish after the user moved on or already started playback.
        if (this == null || !CanPlayVideo || _media.Image != null || videoPlayer.isPrepared || _playWhenPrepared)
            return;

        if (posterCache.TryGet(_media.VideoUrl, out VideoPoster current))
            ApplyPoster(current);
    }

    private void ApplyPoster(VideoPoster poster)
    {
        if (!poster.IsValid)
            return;

        videoSurface.texture = poster.Texture;
        SetVideoAspect(poster.AspectRatio);
        videoSurface.enabled = true;
    }

    private void SetVideoAspect(float aspect)
    {
        if (aspect <= 0f) return;
        if (videoFitter != null) videoFitter.aspectRatio = aspect;
        SetFrameAspect(aspect);
    }

    private void SetFrameAspect(float aspect)
    {
        if (frameFitter == null || aspect <= 0f) return;
        frameFitter.aspectRatio = aspect;
        FrameChanged?.Invoke();
    }

    /// <summary>Rebuilds the label only when the displayed second changes, so playback doesn't allocate every frame.</summary>
    private void RefreshTimeText(double time, double length)
    {
        if (timeText == null)
            return;

        int second = Mathf.FloorToInt((float)time);
        int lengthSecond = Mathf.FloorToInt((float)length);
        if (second == _shownSecond && lengthSecond == _shownLength)
            return;

        _shownSecond = second;
        _shownLength = lengthSecond;
        timeText.text = $"{second / 60}:{second % 60:00} / {lengthSecond / 60}:{lengthSecond % 60:00}";
    }

    private void RefreshPlayState()
    {
        bool isVideo = CanPlayVideo;
        bool isPlaying = isVideo && IsPlaying;
        bool isLoading = isVideo && _playWhenPrepared;

        UIBinding.SetActive(playButton, isVideo && !isPlaying && !isLoading);
        UIBinding.SetActive(playIcon, !isPlaying);
        UIBinding.SetActive(pauseIcon, isPlaying);
    }

    private void EnsureRenderTexture()
    {
        if (_renderTexture != null)
            return;

        _renderTexture = new RenderTexture(videoResolution.x, videoResolution.y, 0) { name = "Project Media Video" };
        _renderTexture.Create();
    }
}

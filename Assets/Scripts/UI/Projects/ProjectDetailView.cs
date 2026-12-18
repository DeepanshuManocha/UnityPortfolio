using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Modal detail view for one <see cref="ProjectData"/>. Hides empty or missing parts instead of leaving gaps:
/// no media hides the gallery (text takes the full width), and an
/// empty (or switched-off) tech stack hides its row. Layout groups reflow the rest.
/// </summary>
[DisallowMultipleComponent]
public class ProjectDetailView : MonoBehaviour
{
    [Header("Modal")]
    [Tooltip("Activated while open. Keep this component outside it so it can open the modal again.")]
    [SerializeField] private GameObject modalRoot;
    [SerializeField] private CanvasGroup modalGroup;
    [SerializeField] private RectTransform panel;
    [SerializeField] private Button closeButton;
    [Tooltip("Optional. Clicking outside the panel closes it.")]
    [SerializeField] private Button backdropButton;

    [Header("Header")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text subtitleText;
    [SerializeField] private TMP_Text mediaCountText;

    [Header("Expanded media")]
    [SerializeField] private RectTransform expandedRoot;
    [SerializeField] private RectTransform expandedSlot;
    [SerializeField] private Button expandButton;
    [SerializeField] private Button mediaBack;
    [SerializeField] private Button mediaLeft;
    [SerializeField] private Button mediaRight;
    [SerializeField] private TMP_Text expandedTitle;
    [SerializeField] private TMP_Text expandedCount;
    [SerializeField] private CanvasGroup panelGroup;

    [Header("Hero")]
    [Tooltip("Hidden when the project has no media, so the text takes the full width.")]
    [SerializeField] private GameObject heroRoot;
    [SerializeField] private ProjectMediaViewer heroViewer;
    [Tooltip("Minimum preview height in canvas units. The column width and available height take priority to avoid cropping.")]
    [SerializeField, Min(1f)] private float minMediaHeight = 320f;
    [Tooltip("Maximum preview height before reserving space for the thumbnails.")]
    [SerializeField, Min(1f)] private float maxMediaHeight = 620f;

    [Header("Canvas Layout")]
    [SerializeField] private RectTransform content;
    [SerializeField] private HorizontalLayoutGroup columns;
    [SerializeField] private ScrollRect description;
    [SerializeField] private RectTransform linkRow;
    [SerializeField] private VerticalLayoutGroup gallery;
    [SerializeField] private LayoutElement mediaSlot;
    [SerializeField] private RectTransform footer;
    [SerializeField] private Button previousProject;
    [SerializeField] private Button nextProject;

    [Header("About & Role")]
    [SerializeField] private GameObject aboutRoot;
    [SerializeField] private TMP_Text aboutText;
    [SerializeField] private GameObject roleRoot;
    [SerializeField] private TMP_Text roleText;

    [Header("Media Strip")]
    [Tooltip("Shown only when there are at least two items to choose from.")]
    [SerializeField] private GameObject mediaRoot;
    [SerializeField] private UIItemViewList<ProjectMediaThumbModel, ProjectMediaThumbView> mediaThumbs;
    [SerializeField, Min(1)] private int thumbsPerPage = 4;
    [SerializeField] private Button previousMediaButton;
    [SerializeField] private Button nextMediaButton;
    [SerializeField] private UIItemViewList<UIOptionModel, UIOptionButtonView> mediaDots;
    [SerializeField] private Color dotColor = new(0.23f, 0.8f, 0.98f, 1f);
    [Tooltip("Optional. Gives video thumbnails without an image their first frame.")]
    [SerializeField] private VideoPosterCache posterCache;

    [Header("Tech Stack")]
    [Tooltip("Untick to hide the Tech Stack for every project; the other sections grow into the space.")]
    [SerializeField] private bool showTechStack = true;
    [SerializeField] private GameObject techStackRoot;
    [SerializeField] private UIItemViewList<TechStackItem, TechStackItemView> techStack;

    [Header("Behaviour")]
    [Tooltip("Disabled while the modal is open, e.g. the camera scroll/swipe input.")]
    [SerializeField] private Behaviour[] disableWhileOpen;
    [SerializeField] private bool closeOnEscape = true;

    [Header("Animation")]
    [SerializeField, Min(0f)] private float openDuration = 0.2f;
    [SerializeField, Min(0f)] private float closeDuration = 0.2f;
    [SerializeField, Range(0.5f, 1f)] private float startScale = 0.965f;
    [SerializeField] private bool useUnscaledTime = true;

    [Header("Sources")]
    [Tooltip("Sections whose card clicks open this view. Leave empty to listen to every ProjectsSectionView in the " +
             "scene (wired in code, so rebuilding a section never loses the link).")]
    [SerializeField] private List<ProjectsSectionView> projectSources = new();

    [Header("Events")]
    [SerializeField] private UnityEvent<ProjectData> opened;
    [SerializeField] private UnityEvent closed;

    private readonly List<ProjectMediaThumbModel> _thumbModels = new();
    private readonly List<UIOptionModel> _dotModels = new();
    private readonly List<TechStackItem> _techItems = new();
    private readonly List<ProjectLinkButton> _linkButtons = new();

    private readonly Dictionary<ProjectsSectionView, UnityAction<ProjectData>> _sourceListeners = new();
    private ProjectsSectionView _source;
    private Action<int> _thumbClicked;
    private Action _posterReady;
    private Action<int> _dotClicked;
    private TweenCallback _deactivateModal;

    private ProjectData _project;
    private Sequence _animation;
    private Vector3 _panelRestingScale = Vector3.one;
    private bool[] _disabledStates;
    private bool _isOpen;
    private bool _isRegisteredModal;
    private int _selectedMedia;
    private int _mediaPage;
    private int _mediaPageCount;
    private bool _expanded;
    private bool _resizePending;
    private GameObject _returnFocus;

    public bool IsOpen => _isOpen;
    public ProjectData Project => _project;

    private void Awake()
    {
        if (heroViewer != null) heroViewer.FrameChanged += SizeMedia;
        _thumbClicked = SelectMedia;
        _posterReady = LayoutGallery;
        _dotClicked = ShowMediaPage;
        _deactivateModal = DeactivateModal;

        if (panel != null)
            _panelRestingScale = panel.localScale;

        UIButtonHover.Attach(closeButton);
        UIButtonHover.Attach(previousMediaButton);
        UIButtonHover.Attach(nextMediaButton);
        UIButtonHover.Attach(previousProject);
        UIButtonHover.Attach(nextProject);
        UIButtonHover.Attach(mediaBack);
        UIButtonHover.Attach(mediaLeft);
        UIButtonHover.Attach(mediaRight);
        AddListener(closeButton, Close);
        AddListener(backdropButton, Close);
        AddListener(previousMediaButton, PreviousMediaPage);
        AddListener(nextMediaButton, NextMediaPage);
        AddListener(previousProject, PreviousProject);
        AddListener(nextProject, NextProject);
        AddListener(expandButton, ExpandMedia);
        AddListener(mediaBack, CollapseMedia);
        AddListener(mediaLeft, PreviousMedia);
        AddListener(mediaRight, NextMedia);

        if (!_isOpen && modalRoot != null)
            modalRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        if (heroViewer != null) heroViewer.FrameChanged -= SizeMedia;
        RemoveListener(closeButton, Close);
        RemoveListener(backdropButton, Close);
        RemoveListener(previousMediaButton, PreviousMediaPage);
        RemoveListener(nextMediaButton, NextMediaPage);
        RemoveListener(previousProject, PreviousProject);
        RemoveListener(nextProject, NextProject);
        RemoveListener(expandButton, ExpandMedia);
        RemoveListener(mediaBack, CollapseMedia);
        RemoveListener(mediaLeft, PreviousMedia);
        RemoveListener(mediaRight, NextMedia);
    }

    private void OnEnable()
    {
        if (projectSources.Count == 0)
            projectSources.AddRange(FindObjectsByType<ProjectsSectionView>(FindObjectsInactive.Include));

        foreach (ProjectsSectionView source in projectSources)
        {
            if (source == null || _sourceListeners.ContainsKey(source)) continue;
            UnityAction<ProjectData> handler = project => OpenFrom(source, project);
            _sourceListeners.Add(source, handler);
            source.ProjectSelected.AddListener(handler);
        }
    }

    private void OnDisable()
    {
        foreach (var pair in _sourceListeners)
        {
            if (pair.Key != null) pair.Key.ProjectSelected.RemoveListener(pair.Value);
        }
        _sourceListeners.Clear();

        _animation?.Kill();
        _animation = null;
        if (_isRegisteredModal)
            SetBlockedBehaviours(false);
        SetRegisteredModal(false);
    }

    private void OnRectTransformDimensionsChange()
    {
        if (_isOpen) _resizePending = true;
    }

    private void Update()
    {
        if (!_isOpen) return;
        if (_resizePending && !_expanded)
        {
            _resizePending = false;
            LayoutContent(_project.Media.Count > 0);
        }
        if (closeOnEscape && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (_expanded) CollapseMedia();
            else Close();
        }
    }

    // Use the authored preview for a single render under the WebGL loader. Bypass
    // Open/Bind so this never selects a project, fires events or requests media.
    internal System.Collections.IEnumerator WarmUpUI()
    {
        if (modalRoot == null || modalGroup == null || modalRoot.activeSelf || _isOpen)
            yield break;

        var clip = description.viewport.GetComponent<RectMask2D>();
        bool wasClipped = clip != null && clip.enabled;
        bool interactive = modalGroup.interactable;
        bool blocksInput = modalGroup.blocksRaycasts;
        float alpha = modalGroup.alpha;

        // A fully transparent canvas can be culled. Include clipped text and
        // images even if the saved preview fits without scrolling.
        modalGroup.interactable = modalGroup.blocksRaycasts = false;
        modalGroup.alpha = 0.01f;
        if (clip != null) clip.enabled = true;
        modalRoot.SetActive(true);
        yield return new WaitForEndOfFrame();

        // A real open owns the canvas state as soon as binding starts.
        if (_isOpen || _animation != null) yield break;
        modalRoot.SetActive(false);
        if (clip != null) clip.enabled = wasClipped;
        modalGroup.alpha = alpha;
        modalGroup.interactable = interactive;
        modalGroup.blocksRaycasts = blocksInput;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        Debug.Log("Project UI preview rendered and released without opening a project.", this);
#endif
    }

    public void Open(ProjectData project)
    {
        // Direct calls can also use navigation when the project belongs to a bound section.
        foreach (var source in projectSources)
        {
            if (source == null || !source.ContainsProject(project)) continue;
            OpenFrom(source, project);
            return;
        }
        OpenFrom(null, project);
    }

    private void OpenFrom(ProjectsSectionView source, ProjectData project)
    {
        if (project == null)
            return;

        if (_expanded) CollapseMedia();
        _source = source;
        _project = project;
        bool wasOpen = _isOpen;
        if (!wasOpen)
        {
            _returnFocus = EventSystem.current?.currentSelectedGameObject;
            _isOpen = true;
            if (!_isRegisteredModal) SetBlockedBehaviours(true);
            SetRegisteredModal(true);
            UIBinding.SetActive(modalRoot, true);
        }

        // Bind while active so new views initialise and layouts rebuild this frame.
        Bind(project, source != null && source.AdjacentProject(project, false) != null,
            source != null && source.AdjacentProject(project, true) != null);
        if (!wasOpen)
            PlayAnimation(true);

        opened?.Invoke(project);
    }

    public void Close()
    {
        if (!_isOpen || _animation != null)
            return;

        if (_expanded) CollapseMedia();
        _isOpen = false;
        WebLinkOpener.CancelPress();
        // Keep background controls and camera input locked through the closing fade.
        PlayAnimation(false);
        closed?.Invoke();
    }

    public void SelectMedia(int index)
    {
        IReadOnlyList<ProjectMedia> media = _project != null ? _project.Media : null;
        if (media == null || index < 0 || index >= media.Count)
            return;

        // Re-selecting the current clip must preserve playback, pause and preparation.
        // Keep photo selections retryable when their download failed.
        if (index == _selectedMedia && heroViewer != null && media[index]?.IsVideo == true &&
            heroViewer.Media == media[index])
            return;

        int page = index / Mathf.Max(1, thumbsPerPage);
        bool changedPage = page != _mediaPage;
        _selectedMedia = index;
        _mediaPage = page;
        string count = media.Count > 1 ? $"{index + 1:00} / {media.Count:00}" : string.Empty;
        UIBinding.SetText(mediaCountText, count);
        UIBinding.SetText(expandedCount, count);
        if (heroViewer != null)
            heroViewer.Show(media[index]);

        if (media.Count < 2) return;
        BindMediaStrip();
        if (changedPage) LayoutGallery();
    }

    public void ExpandMedia()
    {
        if (!_isOpen || _expanded || _animation != null || expandedRoot == null || heroViewer.Media == null) return;
        _expanded = true;
        WebLinkOpener.CancelPress();
        expandedRoot.gameObject.SetActive(true);
        expandButton.gameObject.SetActive(false);
        // Move the active viewer without restarting playback or cancelling preparation.
        heroRoot.transform.SetParent(expandedSlot, false);
        heroViewer.SetPresentation(null);
        panelGroup.interactable = panelGroup.blocksRaycasts = false;
        UIBinding.SetText(expandedTitle, _project.Title);
        UIBinding.SetActive(mediaLeft, _project.Media.Count > 1);
        UIBinding.SetActive(mediaRight, _project.Media.Count > 1);
        EventSystem.current?.SetSelectedGameObject(mediaBack.gameObject);
    }

    public void CollapseMedia()
    {
        if (!_expanded) return;
        _expanded = false;
        heroRoot.transform.SetParent(mediaSlot.transform, false);
        heroViewer.SetPresentation((RectTransform)expandButton.transform);
        expandButton.gameObject.SetActive(true);
        expandedRoot.gameObject.SetActive(false);
        panelGroup.interactable = panelGroup.blocksRaycasts = true;
        SizeMedia();
        EventSystem.current?.SetSelectedGameObject(expandButton.gameObject);
    }

    private void PreviousMedia() => StepMedia(-1);
    private void NextMedia() => StepMedia(1);
    private void StepMedia(int step)
    {
        if (!_expanded) return;
        int count = _project.Media.Count;
        SelectMedia((_selectedMedia + step + count) % count);
    }

    public void ShowMediaPage(int page)
    {
        if (page < 0 || page >= _mediaPageCount || page == _mediaPage)
            return;

        _mediaPage = page;
        BindMediaStrip();
        LayoutGallery();
    }

    public void NextMediaPage()
    {
        ShowMediaPage(_mediaPage + 1);
    }

    public void PreviousMediaPage()
    {
        ShowMediaPage(_mediaPage - 1);
    }

#if UNITY_EDITOR
    // Use the normal data binding without opening a live modal, blocking input or playing a tween.
    public void PreviewInEditor(ProjectData project, bool hasPrevious, bool hasNext)
    {
        if (Application.isPlaying || project == null) return;

        _linkButtons.Clear();
        modalRoot.SetActive(true);
        _project = project;
        Bind(project, hasPrevious, hasNext);
    }
#endif

    private void Bind(ProjectData project, bool hasPrevious, bool hasNext)
    {
        int mediaCount = project.Media.Count;
        bool hasMedia = mediaCount > 0;
        BindProjectNavigation(hasPrevious, hasNext);
        UIBinding.SetText(titleText, project.Title);
        var byline = project.RoleTitle;
        if (!string.IsNullOrWhiteSpace(project.Organization))
            byline = string.IsNullOrWhiteSpace(byline) ? project.Organization
                : $"{byline}<color=#B4C6E6><size=94%>   <voffset=0.15em>.</voffset>   {project.Organization}</size></color>";
        UIBinding.SetText(subtitleText, byline);
        BindBlock(aboutRoot, aboutText, project.About);
        BindBlock(roleRoot, roleText, project.Role);
        BindExternalLinks(project.ExternalLinks);

        if (!hasMedia && heroViewer != null)
            heroViewer.Show(null);
        UIBinding.SetActive(gallery, hasMedia);

        UIBinding.SetActive(heroRoot, hasMedia);
        UIBinding.SetActive(mediaRoot, mediaCount > 1);

        _selectedMedia = -1;
        _mediaPage = 0;
        _mediaPageCount = Mathf.Max(1, Mathf.CeilToInt(mediaCount / (float)Mathf.Max(1, thumbsPerPage)));
        if (hasMedia)
        {
            heroViewer.SetPresentation((RectTransform)expandButton.transform);
            SelectMedia(0);
        }

        BindTechStack(project.TechStack);
        LayoutContent(hasMedia);
    }

    private void SizeMedia()
    {
        if (_expanded || mediaSlot == null || heroViewer == null || heroViewer.Media == null) return;

        // The gallery's padding and spacing are authored in the Canvas.
        float available = ((RectTransform)gallery.transform).rect.height - gallery.padding.vertical;
        if (mediaRoot.activeSelf)
            available -= gallery.spacing + LayoutUtility.GetPreferredHeight((RectTransform)mediaRoot.transform);

        // Keep the thumbnail row steady when switching between different aspect ratios.
        float height = ((RectTransform)gallery.transform).rect.width * 9f / 16f;
        if (!mediaRoot.activeSelf)
            height = ((RectTransform)gallery.transform).rect.width / Mathf.Max(.01f, heroViewer.FrameAspect);
        mediaSlot.preferredHeight = Mathf.Max(0f, Mathf.Min(available, Mathf.Clamp(height, minMediaHeight, maxMediaHeight)));
    }

    private float ThumbnailAspect(ProjectMedia item)
    {
        Vector2 size = item?.ImageSize ?? Vector2.zero;
        if (size.x > 0 && size.y > 0) return size.x / size.y;
        if (item?.IsVideo == true && posterCache != null &&
            posterCache.TryGet(item.VideoUrl, out var poster) && poster.AspectRatio > 0)
            return poster.AspectRatio;
        return 16f / 9f;
    }

    private void SizeThumbnails(int count, bool hasPages)
    {
        if (gallery == null || count == 0 || mediaThumbs.Views.Count < count) return;

        // Keep one height across pages. Each clickable frame follows its own image.
        var thumbs = mediaThumbs.Container;
        var strip = (RectTransform)thumbs.parent;
        var row = strip.GetComponent<HorizontalLayoutGroup>();
        var tiles = thumbs.GetComponent<HorizontalLayoutGroup>();
        float width = ((RectTransform)gallery.transform).rect.width - gallery.padding.horizontal;
        float chrome = row.padding.horizontal + tiles.padding.horizontal;
        if (hasPages)
        {
            chrome += 2f * row.spacing;
            if (previousMediaButton != null)
                chrome += LayoutUtility.GetPreferredWidth((RectTransform)previousMediaButton.transform);
            if (nextMediaButton != null)
                chrome += LayoutUtility.GetPreferredWidth((RectTransform)nextMediaButton.transform);
        }

        var media = _project.Media;
        int perPage = Mathf.Max(1, thumbsPerPage);
        float height = media.Count <= 3 ? 144f : 114f;
        for (int start = 0; start < media.Count; start += perPage)
        {
            int length = Mathf.Min(perPage, media.Count - start);
            float sum = 0f;
            for (int j = 0; j < length; j++)
                sum += ThumbnailAspect(media[start + j]);
            height = Mathf.Min(height, (width - chrome - tiles.spacing * (length - 1)) / sum);
        }
        height = Mathf.Max(1f, height);
        SetTileHeight(strip, height);
        SetTileHeight(thumbs, height);
        float rowWidth = chrome + tiles.spacing * (count - 1);
        for (int i = 0; i < count; i++)
        {
            float tileWidth = height * ThumbnailAspect(_thumbModels[i].Media);
            mediaThumbs.Views[i].SetSize(tileWidth, height);
            rowWidth += tileWidth;
        }

        // Center the whole group so the heading and counter align with its edges.
        var group = mediaRoot.GetComponent<VerticalLayoutGroup>();
        int inset = Mathf.Max(0, Mathf.FloorToInt((width - Mathf.Max(240f, rowWidth)) * .5f));
        var padding = group.padding;
        if (padding.left != inset || padding.right != inset)
            group.padding = new RectOffset(inset, inset, padding.top, padding.bottom);
    }

    private static void SetTileHeight(RectTransform target, float height)
    {
        var element = target.GetComponent<LayoutElement>();
        element.minHeight = element.preferredHeight = height;
    }

    private void LayoutGallery()
    {
        if (mediaRoot.activeSelf && mediaThumbs.IsValid)
        {
            SizeThumbnails(_thumbModels.Count, _mediaPageCount > 1);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)mediaRoot.transform);
        }
        SizeMedia();
#if UNITY_EDITOR
        if (!Application.isPlaying)
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)gallery.transform);
#endif
    }

    private void LayoutContent(bool hasMedia)
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        if (hasMedia) LayoutGallery();

        description.StopMovement();
        // The layout group places My Role immediately after the wrapped About text.
        // Keep the Inspector typography and scroll only when the content actually overflows.
        LayoutRebuilder.ForceRebuildLayoutImmediate(description.content);
        description.content.anchoredPosition = Vector2.zero;
        bool overflow = description.content.rect.height > description.viewport.rect.height + 0.5f;
        description.enabled = overflow;
        if (description.viewport.TryGetComponent<RectMask2D>(out var clip))
            clip.enabled = overflow;
    }

    private void BindExternalLinks(IReadOnlyList<ProjectExternalLink> links)
    {
        if (linkRow == null) return;
        if (Application.isPlaying) WebLinkOpener.CancelPress();
        if (_linkButtons.Count == 0)
            linkRow.GetComponentsInChildren(true, _linkButtons);
        if (_linkButtons.Count == 0) return;

        int count = 0;
        foreach (var link in links)
        {
            if (link == null || !link.TryGetUrl(out string url)) continue;
            if (count == _linkButtons.Count)
                _linkButtons.Add(Instantiate(_linkButtons[0], linkRow, false));

            var button = _linkButtons[count++];
            UIBinding.SetActive(button, true);
            button.Bind(link.Label, url);
        }

        for (int i = count; i < _linkButtons.Count; i++)
            UIBinding.SetActive(_linkButtons[i], false);
        UIBinding.SetActive(linkRow, count > 0);
    }

    private static void BindBlock(GameObject root, TMP_Text text, string value)
    {
        bool hasValue = !string.IsNullOrEmpty(value);
        UIBinding.SetActive(root, hasValue);
        if (hasValue && text != null)
        {
            text.richText = true;
            UIBinding.SetText(text, value);
        }
    }

    private void BindMediaStrip()
    {
        IReadOnlyList<ProjectMedia> media = _project.Media;
        int perPage = Mathf.Max(1, thumbsPerPage);
        int start = _mediaPage * perPage;
        int end = Mathf.Min(start + perPage, media.Count);

        _thumbModels.Clear();
        for (int i = start; i < end; i++)
            _thumbModels.Add(new ProjectMediaThumbModel(i, media[i], i == _selectedMedia, _thumbClicked,
                Application.isPlaying ? posterCache : null, _posterReady));
        mediaThumbs.Bind(_thumbModels);

        bool hasPages = _mediaPageCount > 1;
        UIBinding.SetActive(previousMediaButton, hasPages);
        UIBinding.SetActive(nextMediaButton, hasPages);
        UIBinding.SetActive(mediaDots.Container, hasPages);
        if (!hasPages)
            return;

        if (previousMediaButton != null)
            previousMediaButton.interactable = _mediaPage > 0;
        if (nextMediaButton != null)
            nextMediaButton.interactable = _mediaPage < _mediaPageCount - 1;

        _dotModels.Clear();
        for (int i = 0; i < _mediaPageCount; i++)
            _dotModels.Add(new UIOptionModel(i, null, dotColor, i == _mediaPage, _dotClicked));
        mediaDots.Bind(_dotModels);
    }

    private void BindTechStack(IReadOnlyList<TechStackItem> items)
    {
        _techItems.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] != null)
                _techItems.Add(items[i]);
        }

        if (techStackRoot == null) return;
        bool isVisible = showTechStack && _techItems.Count > 0;
        UIBinding.SetActive(techStackRoot, isVisible);
        if (isVisible)
        {
            techStack.Bind(_techItems);
            for (int i = 0; i < _techItems.Count; ++i)
            {
                var label = techStack.Views[i].GetComponentInChildren<TMP_Text>();
                if (label == null) continue;
                label.fontStyle = FontStyles.Bold;
                label.color = new Color(.84f, .89f, .97f);
                if (i != 0 && _techItems[i].Icon == null)
                    label.text = "<color=#748AB5><voffset=0.16em>.</voffset></color>   " + label.text;
            }
        }
    }

    private void BindProjectNavigation(bool previous, bool next)
    {
        UIBinding.SetActive(footer, previous || next);
        SetDirectionEnabled(previousProject, previous);
        SetDirectionEnabled(nextProject, next);
    }

    private void PreviousProject() => MoveProject(false);
    private void NextProject() => MoveProject(true);

    private void MoveProject(bool forward)
    {
        if (!_isOpen || _animation != null || _source == null) return;
        ProjectData target = _source.AdjacentProject(_project, forward);
        if (target == null) return;

        OpenFrom(_source, target);
    }

    private static void SetDirectionEnabled(Button button, bool enabled)
    {
        button.interactable = enabled;
        button.GetComponent<CanvasGroup>().alpha = enabled ? 1f : 0.45f;
    }

    private void PlayAnimation(bool isOpening)
    {
        _animation?.Kill();
        float duration = isOpening ? openDuration : closeDuration;
        if (modalGroup != null)
        {
            modalGroup.interactable = false;
            modalGroup.blocksRaycasts = true;
        }

        if (duration <= 0f || modalGroup == null)
        {
            if (modalGroup != null)
                modalGroup.alpha = isOpening ? 1f : 0f;
            if (panel != null)
                panel.localScale = _panelRestingScale;
            if (isOpening) FinishOpening();
            else DeactivateModal();
            return;
        }

        if (isOpening)
        {
            modalGroup.alpha = 0f;
            if (panel != null)
                panel.localScale = _panelRestingScale * startScale;
        }

        _animation = DOTween.Sequence()
            .SetUpdate(useUnscaledTime)
            .SetLink(gameObject, LinkBehaviour.KillOnDestroy);
        _animation.Join(modalGroup.DOFade(isOpening ? 1f : 0f, duration).SetEase(isOpening ? Ease.OutQuad : Ease.InQuad));
        if (panel != null)
        {
            Vector3 targetScale = isOpening ? _panelRestingScale : _panelRestingScale * startScale;
            _animation.Join(panel.DOScale(targetScale, duration).SetEase(isOpening ? Ease.OutCubic : Ease.InQuad));
        }

        if (isOpening) _animation.OnComplete(FinishOpening);
        else _animation.OnComplete(_deactivateModal);
    }

    private void FinishOpening()
    {
        _animation = null;
        if (_isOpen && modalGroup != null)
            modalGroup.interactable = true;
        if (_isOpen && closeButton != null) EventSystem.current?.SetSelectedGameObject(closeButton.gameObject);
    }

    private void DeactivateModal()
    {
        _animation = null;
        if (_isOpen) return;
        if (modalGroup != null) modalGroup.blocksRaycasts = false;
        if (modalRoot != null) modalRoot.SetActive(false);
        if (_isRegisteredModal) SetBlockedBehaviours(false);
        SetRegisteredModal(false);
        if (_returnFocus != null && _returnFocus.activeInHierarchy)
            EventSystem.current?.SetSelectedGameObject(_returnFocus);
        _returnFocus = null;
    }

    private void SetBlockedBehaviours(bool isBlocked)
    {
        if (disableWhileOpen == null)
            return;

        _disabledStates ??= new bool[disableWhileOpen.Length];
        for (int i = 0; i < disableWhileOpen.Length; i++)
        {
            Behaviour behaviour = disableWhileOpen[i];
            if (behaviour == null)
                continue;

            if (isBlocked)
            {
                // Remember whether it was running so closing doesn't enable something that was off already.
                _disabledStates[i] = behaviour.enabled;
                behaviour.enabled = false;
            }
            else if (_disabledStates[i])
            {
                behaviour.enabled = true;
            }
        }
    }

    /// <summary>Reports open/close to <see cref="UIModalTracker"/> exactly once per state change.</summary>
    private void SetRegisteredModal(bool isOpen)
    {
        if (_isRegisteredModal == isOpen)
            return;

        _isRegisteredModal = isOpen;
        if (isOpen)
            UIModalTracker.NotifyOpened();
        else
            UIModalTracker.NotifyClosed();
    }

    private static void AddListener(Button button, UnityAction action)
    {
        if (button != null)
            button.onClick.AddListener(action);
    }

    private static void RemoveListener(Button button, UnityAction action)
    {
        if (button != null)
            button.onClick.RemoveListener(action);
    }
}

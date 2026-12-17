using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Modal detail view for one <see cref="ProjectData"/>. Hides empty or missing parts instead of leaving gaps:
/// no media hides the hero (text takes the full width), a single media item hides the Media strip, and an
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
    [Tooltip("Only shown when the project has more than one media item.")]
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
    [SerializeField, Min(0f)] private float openDuration = 0.25f;
    [SerializeField, Min(0f)] private float closeDuration = 0.18f;
    [SerializeField, Range(0.5f, 1f)] private float startScale = 0.95f;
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

    public bool IsOpen => _isOpen;
    public ProjectData Project => _project;

    private void Awake()
    {
        if (heroViewer != null) heroViewer.FrameChanged += SizeMedia;
        _thumbClicked = SelectMedia;
        _dotClicked = ShowMediaPage;
        _deactivateModal = DeactivateModal;

        if (panel != null)
            _panelRestingScale = panel.localScale;

        UIButtonHover.Attach(closeButton);
        UIButtonHover.Attach(previousMediaButton);
        UIButtonHover.Attach(nextMediaButton);
        UIButtonHover.Attach(previousProject);
        UIButtonHover.Attach(nextProject);
        AddListener(closeButton, Close);
        AddListener(backdropButton, Close);
        AddListener(previousMediaButton, PreviousMediaPage);
        AddListener(nextMediaButton, NextMediaPage);
        AddListener(previousProject, PreviousProject);
        AddListener(nextProject, NextProject);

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

    private void Update()
    {
        if (_isOpen && closeOnEscape && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            Close();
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

        _source = source;
        _project = project;
        bool wasOpen = _isOpen;
        if (!wasOpen)
        {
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

        _selectedMedia = index;
        if (heroViewer != null)
            heroViewer.Show(media[index]);

        if (media.Count > 1)
            BindMediaStrip();
    }

    public void ShowMediaPage(int page)
    {
        if (page < 0 || page >= _mediaPageCount || page == _mediaPage)
            return;

        _mediaPage = page;
        BindMediaStrip();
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
        // Text-only projects use the gallery's space. Reverse the type increase on
        // leaving that layout, keeping the sizes authored on the actual TMP labels.
        if (gallery.gameObject.activeSelf != hasMedia)
        {
            float change = hasMedia ? -5f : 5f;
            if (aboutText != null) aboutText.fontSize += change;
            if (roleText != null) roleText.fontSize += change;
        }

        UIBinding.SetText(titleText, project.Title);
        UIBinding.SetText(subtitleText, project.ShortDescription);
        BindBlock(aboutRoot, aboutText, project.About);
        BindBlock(roleRoot, roleText, project.Role);
        BindExternalLinks(project.ExternalLinks);

        if (!hasMedia && heroViewer != null)
            heroViewer.Show(null);
        UIBinding.SetActive(gallery, hasMedia);

        UIBinding.SetActive(heroRoot, mediaCount > 0);
        UIBinding.SetActive(mediaRoot, mediaCount > 1);

        _selectedMedia = -1;
        _mediaPage = 0;
        _mediaPageCount = Mathf.Max(1, Mathf.CeilToInt(mediaCount / (float)Mathf.Max(1, thumbsPerPage)));
        if (mediaCount > 0)
            SelectMedia(0);

        BindTechStack(project.TechStack);
        LayoutContent(hasMedia);
    }

    private float NavigationHeight => footer.gameObject.activeSelf ? footer.rect.height + gallery.spacing : 0f;

    private void SizeMedia()
    {
        if (mediaSlot == null || heroViewer == null || heroViewer.Media == null) return;

        // The gallery's padding and spacing are authored in the Canvas.
        float available = ((RectTransform)gallery.transform).rect.height - gallery.padding.vertical - NavigationHeight;
        if (mediaRoot.activeSelf)
            available -= gallery.spacing + LayoutUtility.GetPreferredHeight((RectTransform)mediaRoot.transform);

        var media = heroViewer.Media;
        float height = !media.IsVideo && media.ImageSize.y > 0f ? media.ImageSize.y : maxMediaHeight;
        height = Mathf.Clamp(height, Mathf.Min(minMediaHeight, maxMediaHeight), maxMediaHeight);
        float fit = Mathf.Min(((RectTransform)gallery.transform).rect.width / heroViewer.FrameAspect, available);
        mediaSlot.preferredHeight = Mathf.Max(0f, Mathf.Min(height, fit));
    }

    private void SizeThumbnails(int count, bool hasPages)
    {
        if (gallery == null || count == 0 || mediaThumbs.Views.Count < count) return;

        // The original 320 x 180 tiles were designed for a full-width row. Reserve
        // space for both paging controls and keep the last page the same tile size.
        var thumbs = mediaThumbs.Container;
        var strip = (RectTransform)thumbs.parent;
        var row = strip.GetComponent<HorizontalLayoutGroup>();
        var tiles = thumbs.GetComponent<HorizontalLayoutGroup>();
        int slots = hasPages ? Mathf.Max(1, thumbsPerPage) : count;
        float space = ((RectTransform)gallery.transform).rect.width - row.padding.horizontal - tiles.padding.horizontal
            - tiles.spacing * (slots - 1);
        if (hasPages)
        {
            space -= 2f * row.spacing;
            if (previousMediaButton != null)
                space -= LayoutUtility.GetPreferredWidth((RectTransform)previousMediaButton.transform);
            if (nextMediaButton != null)
                space -= LayoutUtility.GetPreferredWidth((RectTransform)nextMediaButton.transform);
        }
        float width = Mathf.Clamp(Mathf.Floor(space / slots), 1f, 320f);
        float height = width * 9f / 16f;
        SetTileHeight(strip, height);
        SetTileHeight(thumbs, height);
        for (int i = 0; i < count; i++)
        {
            var tile = mediaThumbs.Views[i].GetComponent<LayoutElement>();
            tile.minWidth = 0f;
            tile.preferredWidth = width;
            tile.minHeight = tile.preferredHeight = height;
        }
    }

    private static void SetTileHeight(RectTransform target, float height)
    {
        var element = target.GetComponent<LayoutElement>();
        element.minHeight = element.preferredHeight = height;
    }

    private void LayoutContent(bool hasMedia)
    {
        // Only a full-width description needs to clear the close and project buttons.
        columns.padding.right = hasMedia ? 0 : Mathf.CeilToInt(((RectTransform)closeButton.transform).rect.width) + 10;
        columns.padding.bottom = hasMedia ? 0 : Mathf.CeilToInt(NavigationHeight);

        // Resolve the authored column widths once. The strip has an explicit height,
        // so only its parent needs to recompute the space reserved below the hero.
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        if (hasMedia)
        {
            if (mediaRoot.activeSelf && mediaThumbs.IsValid)
            {
                SizeThumbnails(_thumbModels.Count, _mediaPageCount > 1);
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)mediaRoot.transform);
            }

            SizeMedia();
            // Runtime layout elements schedule their own refresh before rendering.
            // Editor previews also need final positions immediately for serialization.
#if UNITY_EDITOR
            if (!Application.isPlaying)
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)gallery.transform);
#endif
        }

        description.StopMovement();
        // Measure at the final width even when scrolling was previously disabled.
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
            _thumbModels.Add(new ProjectMediaThumbModel(i, media[i], i == _selectedMedia, _thumbClicked, Application.isPlaying ? posterCache : null));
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
            techStack.Bind(_techItems);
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

        _source.RevealProject(target);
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
            _animation.Join(panel.DOScale(targetScale, duration).SetEase(isOpening ? Ease.OutBack : Ease.InQuad));
        }

        if (isOpening) _animation.OnComplete(FinishOpening);
        else _animation.OnComplete(_deactivateModal);
    }

    private void FinishOpening()
    {
        _animation = null;
        if (_isOpen && modalGroup != null)
            modalGroup.interactable = true;
    }

    private void DeactivateModal()
    {
        _animation = null;
        if (_isOpen) return;
        if (modalGroup != null) modalGroup.blocksRaycasts = false;
        if (modalRoot != null) modalRoot.SetActive(false);
        if (_isRegisteredModal) SetBlockedBehaviours(false);
        SetRegisteredModal(false);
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

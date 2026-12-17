using System;
using DG.Tweening;
using UnityEngine.EventSystems;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public readonly struct ProjectCardModel
{
    public readonly ProjectData Project;
    public readonly Action<ProjectData> OnSelected;

    public ProjectCardModel(ProjectData project, Action<ProjectData> onSelected)
    {
        Project = project;
        OnSelected = onSelected;
    }
}

/// <summary>The full card owns the click. The action label is a visual cue only.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Button))]
public class ProjectCardView : MonoBehaviour, IUIItemView<ProjectCardModel>, IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler
{
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text descriptionText;
    [SerializeField] private RectTransform info;
    [SerializeField] private UIItemViewList<UILabelChip, UILabelChipView> tags = new();
    [SerializeField] private GameObject thumbnailFrame;
    [SerializeField] private Image thumbnailImage;
    [SerializeField] private AspectRatioFitter thumbnailFitter;
    [SerializeField, Min(0f)] private float thumbnailGutter = 212f;

    [Header("Interaction")]
    [SerializeField] private RectTransform surface;
    [SerializeField] private Image border;
    [SerializeField] private Image actionFill;
    [SerializeField] private Color outlineAccent = new(0.38f, 0.84f, 1f);
    [SerializeField] private Color hoverOutline = new(0.32f, 0.92f, 1f);
    [SerializeField] private Color hoverFill = new(0.20f, 0.33f, 0.70f);

    [Header("Card hover")]
    [Tooltip("Scale while the pointer is over a card. 1 keeps the original size.")]
    [SerializeField, Range(0.8f, 1f)] private float hoverScale = 0.94f;
    [Tooltip("Seconds to shrink on hover or return to normal on exit.")]
    [SerializeField, Min(0.01f)] private float hoverDuration = UIButtonHover.Duration;
    [SerializeField] private Ease hoverEase = Ease.InOutSine;

    [Header("First project hint")]
    [Tooltip("Pulse the first card until the visitor opens a project in this session.")]
    [SerializeField] private bool showIntroCue = true;
    [Tooltip("Fraction to shrink before returning to the card's normal size.")]
    [SerializeField, Range(0f, 0.08f)] private float pulseAmount = 0.06f;
    [Tooltip("Seconds before each pulse, including the first pulse after hover ends.")]
    [SerializeField, Min(0f)] private float pulseDelay = 0.30f;
    [SerializeField, Min(0.01f)] private float shrinkDuration = 0.28f;
    [SerializeField, Min(0.01f)] private float expandDuration = 0.44f;
    [Tooltip("Extra rest in seconds after the card expands. The full cycle is delay + shrink + expand + rest.")]
    [SerializeField, Min(0f)] private float pulseRest = 1.30f;
    [SerializeField] private Ease pulseEase = Ease.InOutSine;

    [Header("Glow tap")]
    [SerializeField] private UnityEngine.UI.Image cardFill;
    [SerializeField] private UnityEngine.UI.Image cardGlow;
    [SerializeField] private UnityEngine.UI.Image actionGlow;
    [SerializeField] private UnityEngine.UI.Image actionOutline;
    [SerializeField] private Color pulseOutline = new(0.35f, 0.91f, 1f);
    [SerializeField] private Color pulseActionOutline = new(0.635f, 0.965f, 1f);
    [SerializeField] private Color pulseActionFill = new(0.10f, 0.42f, 0.59f);

    private ProjectCardModel _model;
    private Button _button;
    private Color _baseFill;
    private Color _baseBorder;
    private Color _baseCardFill;
    private Color _baseActionOutline;
    private Tween _motion;
    private bool _hintActive;
    private static ProjectCardView _hovered;
    private int? _pressedPointer;
    private bool HasFeedback => _hovered == this || _pressedPointer.HasValue;
    private bool CanPress => _button != null && _button.isActiveAndEnabled && _button.IsInteractable() && Project != null;

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern void PortfolioProjectCursor(int active);
#endif

    public ProjectData Project => _model.Project;

    private void Awake()
    {
        _button = GetComponent<Button>();
        _button.onClick.AddListener(HandleClick);
        if (actionFill != null) _baseFill = actionFill.color;
        if (cardFill != null) _baseCardFill = cardFill.color;
        if (actionOutline != null) _baseActionOutline = actionOutline.color;
    }

    private void OnDestroy()
    {
        if (_button != null) _button.onClick.RemoveListener(HandleClick);
    }

    public void Bind(ProjectCardModel model)
    {
        if (model.Project != Project) ResetCard();
        _model = model;
        ProjectData project = model.Project;
        if (project == null) return;

        // Keep the authored project hue while lifting the contrast against the dark display.
        _baseBorder = Color.Lerp(project.OutlineColor, outlineAccent, 0.4f);
        _baseBorder.a = 1f;
        if (border != null && !HasFeedback) border.color = _baseBorder;
        UIBinding.SetText(titleText, project.Title);
        UIBinding.SetText(descriptionText, project.ShortDescription);
        UIBinding.SetSprite(thumbnailImage, project.Thumbnail, thumbnailFitter);
        bool hasThumbnail = project.Thumbnail != null && thumbnailFrame != null;
        UIBinding.SetActive(thumbnailFrame, hasThumbnail);
        if (info != null)
        {
            // Mirror the authored left margin and reserve space for an optional image on the right.
            float inset = info.offsetMin.x + (hasThumbnail ? thumbnailGutter : 0f);
            info.offsetMax = new Vector2(-inset, info.offsetMax.y);
            // With a thumbnail the whole column is already clear of the top-right action.
            if (titleText != null)
            {
                Vector4 margin = titleText.margin;
                margin.z = hasThumbnail ? 0f : 180f;
                titleText.margin = margin;
            }
        }

        tags.Bind(project.Tags);
        FitTagRow();
    }

    private void FitTagRow()
    {
        if (info == null || info.rect.width <= 0f || tags.Container == null) return;
        var chips = tags.Views;
        float width = 0f;
        int count = 0;
        for (int i = 0; i < chips.Count; i++)
        {
            var chip = chips[i];
            if (chip == null || !chip.gameObject.activeSelf) continue;
            width += chip.GetPreferredWidth(1f);
            count++;
        }

        if (width <= 0f) return;
        float available = info.rect.width;
        if (tags.Container.TryGetComponent(out HorizontalLayoutGroup row))
            available -= row.padding.horizontal + row.spacing * (count - 1);

        float scale = Mathf.Clamp01(available / width);
        for (int i = 0; i < chips.Count; i++)
            if (chips[i] != null && chips[i].gameObject.activeSelf) chips[i].SetScale(scale);
    }

    // The root stays fixed for raycasting and the camera reveal. Only the artwork scales.
    internal void SetIntroCue(bool active)
    {
        bool wanted = active && showIntroCue && isActiveAndEnabled && surface != null;
        if (_hintActive == wanted) return;
        _hintActive = wanted;
        if (!HasFeedback) UpdateMotion();
    }

    private void UpdateMotion()
    {
        _motion?.Kill();
        _motion = null;
        if (surface == null) return;

        // A press takes priority over both hover and the first-project hint.
        if (_pressedPointer.HasValue)
        {
            surface.localScale = Vector3.one * UIButtonHover.PressedScale;
            return;
        }

        float target = _hovered == this ? hoverScale : 1f;
        if (Mathf.Approximately(surface.localScale.x, target))
        {
            StartHint();
            return;
        }

        _motion = surface.DOScale(target, hoverDuration)
            .SetEase(hoverEase).SetUpdate(true).OnComplete(StartHint);
    }

    private void StartHint()
    {
        _motion = null;
        if (!_hintActive || HasFeedback || !isActiveAndEnabled || pulseAmount <= 0f) return;

        // Only the hinted card draws the halos. One envelope keeps the light and scale in sync.
        SetGlowsEnabled(true);
        _motion = DOTween.Sequence().SetUpdate(true).SetLoops(-1)
            .AppendInterval(pulseDelay)
            .Append(DOVirtual.Float(0f, 1f, shrinkDuration, ApplyPulse).SetEase(pulseEase))
            .Append(DOVirtual.Float(1f, 0f, expandDuration, ApplyPulse).SetEase(pulseEase))
            .AppendInterval(pulseRest)
            .OnKill(ResetHintColors);
    }

    private void SetGlowsEnabled(bool visible)
    {
        // Keep the solid centre of the glow sprite from tinting the text background.
        if (cardFill != null)
        {
            Color face = _baseCardFill;
            if (visible) face.a = 1f;
            cardFill.color = face;
        }
        if (cardGlow != null) cardGlow.enabled = visible;
        if (actionGlow != null) actionGlow.enabled = visible;
        if (visible) SetGlowAlpha(0f);
    }

    private void SetGlowAlpha(float amount)
    {
        if (cardGlow != null) cardGlow.canvasRenderer.SetAlpha(amount);
        if (actionGlow != null) actionGlow.canvasRenderer.SetAlpha(amount);
    }

    private void ApplyPulse(float amount)
    {
        surface.localScale = Vector3.one * (1f - pulseAmount * amount);
        SetGlowAlpha(amount);
        if (border != null) border.color = Color.Lerp(_baseBorder, pulseOutline, amount);
        if (actionFill != null) actionFill.color = Color.Lerp(_baseFill, pulseActionFill, amount);
        if (actionOutline != null) actionOutline.color = Color.Lerp(_baseActionOutline, pulseActionOutline, amount);
    }

    // A hover, press or page change can interrupt the pulse at any point.
    private void ResetHintColors()
    {
        SetGlowsEnabled(false);
        if (border != null) border.color = _baseBorder;
        if (actionFill != null) actionFill.color = _baseFill;
        if (actionOutline != null) actionOutline.color = _baseActionOutline;
    }

    private void ResetCard()
    {
        _hintActive = false;
        _motion?.Kill();
        _motion = null;
        ClearFeedback(false);
        if (surface != null && _button != null) surface.localScale = Vector3.one;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (UIButtonHover.IsTouch(eventData)) return;
        if (_hovered == this || !CanPress) return;
        if (_hovered != null && _hovered != this) _hovered.ClearFeedback();
        _hovered = this;
        RefreshFeedback();
#if UNITY_WEBGL && !UNITY_EDITOR
        PortfolioProjectCursor(1);
#endif
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (UIButtonHover.IsTouch(eventData))
        {
            if (_pressedPointer == eventData.pointerId) ReleasePress();
            return;
        }
        ClearFeedback();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left || _pressedPointer.HasValue || !CanPress) return;
        _pressedPointer = eventData.pointerId;
        RefreshFeedback();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && _pressedPointer == eventData.pointerId)
            ReleasePress();
    }

    // A drag can start and end on the same wide card. Once it crosses the
    // EventSystem drag threshold it should no longer activate the button.
    public void OnBeginDrag(PointerEventData eventData) => eventData.eligibleForClick = false;
    public void OnDrag(PointerEventData eventData) { }

    private void ReleasePress()
    {
        _pressedPointer = null;
        RefreshFeedback();
    }

    private void RefreshFeedback(bool animate = true)
    {
        if (animate) UpdateMotion();
        if (border != null) border.color = HasFeedback ? hoverOutline : _baseBorder;
        if (actionFill != null) actionFill.color = HasFeedback ? hoverFill : _baseFill;
    }

    private void OnDisable() => ResetCard();

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) ClearFeedback();
    }

    private void ClearFeedback(bool animate = true)
    {
        if (!HasFeedback) return;
        _pressedPointer = null;
        if (_hovered == this)
        {
            _hovered = null;
#if UNITY_WEBGL && !UNITY_EDITOR
            PortfolioProjectCursor(0);
#endif
        }
        RefreshFeedback(animate);
    }

    private void HandleClick()
    {
        if (Project != null) _model.OnSelected?.Invoke(Project);
        ClearFeedback();
    }
}

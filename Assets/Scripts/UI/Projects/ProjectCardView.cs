using System;
using DG.Tweening;
using UnityEngine.EventSystems;
using TMPro;
using UnityEngine;
using Button = UnityEngine.UI.Button;
using Image = UnityEngine.UI.Image;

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
    IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, ISelectHandler, IDeselectHandler
{
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text roleText;
    [SerializeField] private ProjectCoverGraphic cover;
    [SerializeField] private RectTransform info;
    [SerializeField] private RectTransform titleArrow;
    [SerializeField] private CanvasGroup action;
    [SerializeField] private Image hoverShade;
    [SerializeField] private RectTransform surface;
    [SerializeField] private Image border;
    [SerializeField] private Color outline = new Color32(167, 211, 254, 90);
    [SerializeField] private Color hoverOutline = new Color32(98, 241, 228, 255);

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
    [SerializeField] private Image cardGlow;
    [SerializeField] private Color pulseOutline = new Color32(115, 255, 238, 255);

    private readonly ProjectPhotoSlot _photo = new();
    private ProjectCardModel _model;
    private Button _button;
    private Tween _reveal;
    private float _progress;
    private bool _focused;
    private Color RestingBorder => _hintActive ? hoverOutline : outline;
    private Tween _motion;
    private bool _hintActive;
    private static ProjectCardView _hovered;
    private int? _pressedPointer;
    private bool HasFeedback => _focused || _hovered == this || _pressedPointer.HasValue;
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
    }

    private void OnDestroy()
    {
        if (_button != null) _button.onClick.RemoveListener(HandleClick);
    }

    private void OnEnable()
    {
        if (Project != null) _photo.BindCover(this, cover, Project);
    }

    public void Bind(ProjectCardModel model)
    {
        if (model.Project != Project) ResetCard();
        _model = model;
        ProjectData project = model.Project;
        _photo.BindCover(this, cover, project);
        if (project == null) return;

        UIBinding.SetText(titleText, project.Title);
        UIBinding.SetText(roleText, project.RoleTitle);
        if (border != null) border.color = HasFeedback ? hoverOutline : RestingBorder;
        if (titleArrow != null && titleText != null)
        {
            // Reserve space for the arrow even when the title needs to shrink.
            float width = Mathf.Min(titleText.preferredWidth, titleText.rectTransform.rect.width) - titleText.margin.z;
            titleArrow.anchoredPosition = new Vector2(width + 46f, 0f);
        }
    }

    // The root stays fixed for raycasting and the camera reveal. Only the artwork scales.
    internal void SetIntroCue(bool active)
    {
        bool wanted = active && showIntroCue && isActiveAndEnabled && surface != null;
        if (_hintActive == wanted) return;
        _hintActive = wanted;
        if (!HasFeedback) RefreshFeedback();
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

        float target = HasFeedback ? hoverScale : 1f;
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
        if (cardGlow != null) { cardGlow.enabled = true; cardGlow.canvasRenderer.SetAlpha(0f); }
        _motion = DOTween.Sequence().SetUpdate(true).SetLoops(-1)
            .AppendInterval(pulseDelay)
            .Append(DOVirtual.Float(0f, 1f, shrinkDuration, ApplyPulse).SetEase(pulseEase))
            .Append(DOVirtual.Float(1f, 0f, expandDuration, ApplyPulse).SetEase(pulseEase))
            .AppendInterval(pulseRest)
            .OnKill(ResetHintColors);
    }

    private void ApplyPulse(float amount)
    {
        surface.localScale = Vector3.one * (1f - pulseAmount * amount);
        if (cardGlow != null) cardGlow.canvasRenderer.SetAlpha(amount);
        if (border != null) border.color = Color.Lerp(hoverOutline, pulseOutline, amount);
    }

    private void ResetHintColors()
    {
        if (cardGlow != null) cardGlow.enabled = false;
        if (border != null) border.color = RestingBorder;
    }

    private void ResetCard()
    {
        _hintActive = false;
        _motion?.Kill();
        _motion = null;
        _reveal?.Kill();
        _reveal = null;
        ClearFeedback(false);
        ApplyReveal(0f);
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

    public void OnSelect(BaseEventData data)
    {
        if (data is PointerEventData || !CanPress) return;
        _focused = true;
        RefreshFeedback();
    }

    public void OnDeselect(BaseEventData data)
    {
        if (!_focused) return;
        _focused = false;
        RefreshFeedback();
    }

    private void ApplyReveal(float t)
    {
        _progress = t;
        if (info != null) info.anchoredPosition = new Vector2(0f, 66f * t);
        if (action != null) action.alpha = t;
        if (hoverShade != null)
        {
            Color tint = hoverShade.color;
            tint.a = t * .52f;
            hoverShade.color = tint;
        }
        if (titleArrow != null) UIBinding.SetActive(titleArrow, t < .35f);
    }

    private void RefreshFeedback(bool animate = true)
    {
        if (animate) UpdateMotion();
        if (border != null) border.color = HasFeedback ? hoverOutline : RestingBorder;
        float target = HasFeedback ? 1f : 0f;
        _reveal?.Kill();
        if (!animate || Mathf.Approximately(_progress, target)) ApplyReveal(target);
        else _reveal = DOVirtual.Float(_progress, target, hoverDuration, ApplyReveal).SetEase(Ease.OutSine).SetUpdate(true);
    }

    private void OnDisable()
    {
        _photo.Release(cover);
        ResetCard();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) ClearFeedback();
    }

    private void ClearFeedback(bool animate = true)
    {
        if (!HasFeedback) return;
        _focused = false;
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

using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// The chapter header stays visible while the camera travels. The X button hides the panel until the next transition.
/// Moving on from the last step ends the tour and remembers it in PlayerPrefs (IndexedDB on WebGL).
/// The panel also steps aside while any modal (see <see cref="UIModalTracker"/>) is open.
/// </summary>
[DisallowMultipleComponent]
public class OnboardingTourView : MonoBehaviour
{
    [Header("Content")]
    [SerializeField] private OnboardingTourData data;
    [SerializeField] private CameraSwitcher cameraSwitcher;

    [Header("Panel")]
    [SerializeField] private RectTransform panel;
    [SerializeField] private CanvasGroup panelGroup;
    [SerializeField] private Button closeButton;
    [SerializeField] private CanvasGroup completionNotice;

    [Header("Header")]
    [SerializeField] private TMP_Text eyebrowText;
    [SerializeField] private OnboardingTrailView visibleTrail;
    [SerializeField] private OnboardingChapterRoll chapterRoll;
    [SerializeField] private UIItemViewList<UIOptionModel, UIOptionButtonView> stepDashes;
    [SerializeField] private Color dashColor = new(0.55f, 0.4f, 1f, 1f);
    [SerializeField] private TMP_Text currentStepText;
    [SerializeField] private TMP_Text totalStepsText;

    [Header("Step")]
    [SerializeField] private TMP_Text titleLeadText;
    [SerializeField] private TMP_Text titleHighlightText;
    [SerializeField] private TMPTextGradient titleHighlightGradient;
    [SerializeField] private TMP_Text descriptionText;
    [SerializeField] private GameObject instructionRoot;
    [SerializeField] private Image instructionIcon;
    [SerializeField] private TMP_Text instructionText;

    [Header("Persistence")]
    [SerializeField] private bool showOnlyOnce = true;
    [SerializeField] private string completedKey = "Portfolio.OnboardingTour.Completed";
    [Tooltip("Editor only: ignore the saved flag so the tour shows on every Play.")]
    [SerializeField] private bool alwaysShowInEditor;

    [Header("Animation")]
    [SerializeField, Min(0f)] private float showDelay = 0.6f;
    [SerializeField, Min(0f)] private float panelFadeDuration = 0.35f;
    [SerializeField] private float panelSlideDistance = 40f;
    [SerializeField] private bool useUnscaledTime = true;

    [Header("Events")]
    [SerializeField] private UnityEvent completed;

    private readonly List<UIOptionModel> _dashModels = new();
    private Action<int> _dashClicked;
    private Action<bool> _modalChanged;
    private TweenCallback _clearPanelTween;
    private TweenCallback _deactivate;
    private Sequence _panelTween;
    private Vector2 _panelRestingPosition;
    private string _highlightHex;
    private int _stepIndex = -1;
    private int _rollDestination = -1;
    private bool _bodySwapped;
    private int _pendingCameraIndex = -1;
    private bool _isRunning;
    private bool _isDismissed;
    private bool _isWaitingForTransition;
    private bool _isPanelVisible = true;

    public bool IsRunning => _isRunning;

    // The Inspector and the Hierarchy share one saved setting. Deactivating the
    // route also removes its checkpoint buttons from UI raycasts.
    public bool ShowCheckpointTrail
    {
        get => visibleTrail != null && visibleTrail.gameObject.activeSelf;
        set
        {
            if (visibleTrail != null && visibleTrail.gameObject.activeSelf != value)
                visibleTrail.gameObject.SetActive(value);
        }
    }

    /// <summary>Raised when the tour starts (true) and when it ends (false).</summary>
    public event Action<bool> RunningChanged;
    public int StepIndex => _stepIndex;

    private void Awake()
    {
        _dashClicked = GoToStep;
        _modalChanged = HandleModalChanged;
        _clearPanelTween = ClearPanelTween;
        _deactivate = Deactivate;
        if (visibleTrail != null)
        {
            // The legacy dashes are a fallback for a missing setup only.
            bool hasGuide = data != null && visibleTrail.Supports(data.Steps.Count);
            stepDashes.Container.gameObject.SetActive(!hasGuide);
            if (hasGuide) visibleTrail.Initialise(this);
            else
            {
                ShowCheckpointTrail = false;
                visibleTrail = null;
            }
        }
        if (panel != null)
            _panelRestingPosition = panel.anchoredPosition;
        UIButtonHover.Attach(closeButton);
        if (closeButton != null)
            closeButton.onClick.AddListener(Dismiss);
    }

    private void Start()
    {
        if (data == null || data.Steps.Count == 0 || HasCompleted())
        {
            Deactivate();
            return;
        }

        Begin(showDelay);
    }

    private void OnDestroy()
    {
        if (closeButton != null)
            closeButton.onClick.RemoveListener(Dismiss);
        StopListening();
        _panelTween?.Kill();
    }

    /// <summary>Only runs while waiting for a camera transition to settle.</summary>
    private void Update()
    {
        if (!_isWaitingForTransition)
        {
            enabled = false;
            return;
        }

        if ((cameraSwitcher != null && cameraSwitcher.IsTransitioning) ||
            (_rollDestination >= 0 && _panelTween != null))
            return;

        bool rolled = _rollDestination >= 0;
        _rollDestination = -1;
        _isWaitingForTransition = false;
        enabled = false;
        // Finish only after arriving back home from Skills. Backtracking keeps the tour open.
        if (_stepIndex == data.Steps.Count - 1 && _pendingCameraIndex == data.Steps[0].CameraIndex)
        {
            if (rolled) _isPanelVisible = false;
            Complete();
            return;
        }

        ShowStepForCamera(_pendingCameraIndex, 0f);
        RefreshInput();
    }

    /// <summary>X button: hides the panel until the next camera transition finishes; on the last step it ends the tour.</summary>
    public void Dismiss()
    {
        if (!CanInteract)
            return;

        // Closing the last step finishes the tour (which also brings back tour-hidden quick links).
        if (_stepIndex == data.Steps.Count - 1)
        {
            Complete();
            return;
        }

        _isDismissed = true;
        RefreshVisibility(0f);
    }

    /// <summary>Moves the camera to the step's camera; the step shows once the transition settles.</summary>
    public void GoToStep(int stepIndex)
    {
        if (!CanInteract || stepIndex < 0 || stepIndex >= data.Steps.Count)
            return;

        if (cameraSwitcher != null)
            cameraSwitcher.GoTo(data.Steps[stepIndex].CameraIndex);
        else
            ShowStep(stepIndex, 0f);
    }

    /// <summary>Clears the saved progress and runs the tour again from the step of the current camera.</summary>
    public void RestartFromCurrentCamera()
    {
        ResetProgress();
        if (data == null || data.Steps.Count == 0)
            return;

        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        _panelTween?.Kill();
        _panelTween = null;
        StopListening();
        Begin(0f);
    }

    [ContextMenu("Reset Tour Progress")]
    public void ResetProgress()
    {
        PlayerPrefs.DeleteKey(completedKey);
        PlayerPrefs.Save();
    }

    private void Begin(float delay)
    {
        bool wasRunning = _isRunning;
        _isRunning = true;
        _isDismissed = false;
        _isWaitingForTransition = false;
        _stepIndex = -1;
        _rollDestination = -1;
        if (completionNotice != null)
            completionNotice.gameObject.SetActive(false);
        _highlightHex = ColorUtility.ToHtmlStringRGB(data.InstructionHighlightColor);
        UIBinding.SetText(eyebrowText, data.Eyebrow);
        UIBinding.SetText(totalStepsText, "/ " + data.Steps.Count.ToString("00"));

        StartListening();
        SetPanelHidden();
        enabled = false;

        int cameraIndex = cameraSwitcher != null ? cameraSwitcher.CurrentIndex : data.Steps[0].CameraIndex;
        ShowStepForCamera(cameraIndex, delay);
        if (!wasRunning)
            RunningChanged?.Invoke(true);
    }

    private void Complete()
    {
        if (!_isRunning)
            return;

        _isRunning = false;
        _isWaitingForTransition = false;
        if (showOnlyOnce)
        {
            PlayerPrefs.SetInt(completedKey, 1);
            PlayerPrefs.Save(); // flushes to IndexedDB on WebGL
        }

        StopListening();
        PlayPanel(false, 0f);
        RunningChanged?.Invoke(false);
        completed?.Invoke();
    }

    private bool HasCompleted()
    {
#if UNITY_EDITOR
        if (alwaysShowInEditor)
            return false;
#endif
        return showOnlyOnce && PlayerPrefs.GetInt(completedKey, 0) == 1;
    }

    private void HandleCameraChanged(int cameraIndex, CinemachineCamera _)
    {
        int destination = data.FindStepForCamera(cameraIndex);
        _rollDestination = -1;
        _pendingCameraIndex = cameraIndex;
        _isDismissed = false;
        _isWaitingForTransition = true;
        enabled = true;
        if (chapterRoll != null && _isPanelVisible && _stepIndex >= 0 && destination >= 0)
        {
            _panelTween?.Kill();
            _rollDestination = destination;
            _bodySwapped = false;
            chapterRoll.Begin(data, _stepIndex, destination);
            if (visibleTrail != null) visibleTrail.StartTravel(_stepIndex, destination);
            float duration = FinishingRoll ? OnboardingChapterRoll.FinishDuration : OnboardingChapterRoll.Duration;
            _panelTween = DOTween.Sequence().SetUpdate(useUnscaledTime).SetLink(gameObject)
                .Append(DOVirtual.Float(0f, duration, duration, SampleRoll).SetEase(Ease.Linear))
                .OnComplete(_clearPanelTween);
            cameraSwitcher.HoldInputDuring(_panelTween);
            RefreshInput();
            return;
        }
        RefreshVisibility(0f);
    }

    private bool FinishingRoll => _stepIndex == data.Steps.Count - 1 && _rollDestination == 0;

    private void SampleRoll(float elapsed)
    {
        if (FinishingRoll)
            panelGroup.alpha = 1f - Mathf.SmoothStep(0f, 1f, (elapsed - 1.74f) / .255f);
        else if (!_bodySwapped && elapsed >= OnboardingChapterRoll.BodyHiddenAt)
        {
            BindBody(_rollDestination);
            chapterRoll.MeasureBody();
            _bodySwapped = true;
        }
        chapterRoll.Sample(elapsed);
        if (ShowCheckpointTrail) visibleTrail.SampleTravel(elapsed);
    }

    private void HandleModalChanged(bool isAnyOpen)
    {
        if (isAnyOpen) _rollDestination = -1;
        RefreshVisibility(0f);
    }

    private void ShowStepForCamera(int cameraIndex, float delay)
    {
        int step = data.FindStepForCamera(cameraIndex);
        if (step < 0)
        {
            _stepIndex = -1;
            RefreshVisibility(0f);
            return;
        }

        ShowStep(step, delay);
    }

    private void ShowStep(int stepIndex, float delay)
    {
        _stepIndex = stepIndex;
        BindStep();
        RefreshVisibility(delay);
    }

    private void BindBody(int index)
    {
        OnboardingStep step = data.Steps[index];
        UIBinding.SetText(descriptionText, step.Description);

        bool hasInstruction = step.HasInstruction;
        UIBinding.SetActive(instructionRoot, hasInstruction);
        if (hasInstruction)
        {
            UIBinding.SetIcon(instructionIcon, step.InstructionIcon);
            UIBinding.SetText(instructionText, FormatInstruction(step));
        }
    }

    private void BindStep()
    {
        OnboardingStep step = data.Steps[_stepIndex];
        UIBinding.SetText(titleLeadText, step.TitleLead);
        UIBinding.SetText(titleHighlightText, step.TitleHighlight);
        if (titleHighlightGradient != null)
            titleHighlightGradient.SetGradient(data.TitleHighlightGradient);
        UIBinding.SetText(currentStepText, (_stepIndex + 1).ToString("00"));
        BindBody(_stepIndex);
        if (chapterRoll != null) chapterRoll.Show();
        if (visibleTrail != null)
        {
            visibleTrail.Select(_stepIndex);
            return;
        }

        IReadOnlyList<OnboardingStep> steps = data.Steps;
        _dashModels.Clear();
        for (int i = 0; i < steps.Count; i++)
            _dashModels.Add(new UIOptionModel(i, null, dashColor, i == _stepIndex, _dashClicked));
        stepDashes.Bind(_dashModels);
    }

    private string FormatInstruction(OnboardingStep step)
    {
        bool touch = ScrollSwipeCameraInput.UsesTouch;
        string action = touch ? step.TouchInstructionHighlight : step.InstructionHighlight;
        string instruction = touch ? step.TouchInstruction : step.Instruction;
        if (string.IsNullOrEmpty(action))
            return instruction;

        return $"<color=#{_highlightHex}>{action}</color> {instruction}";
    }

    private void RefreshVisibility(float delay)
    {
        bool isVisible = _isRunning && !_isDismissed && !_isWaitingForTransition && _stepIndex >= 0 &&
                         !UIModalTracker.IsAnyOpen;
        PlayPanel(isVisible, delay);
    }

    private bool CanInteract => _isRunning && _isPanelVisible && !_isWaitingForTransition &&
                                _panelTween == null && !UIModalTracker.IsAnyOpen &&
                                (cameraSwitcher == null || !cameraSwitcher.IsInputLocked);

    private void RefreshInput()
    {
        if (visibleTrail != null) visibleTrail.SetInput(CanInteract);
        if (panelGroup == null) return;
        panelGroup.interactable = CanInteract;
        panelGroup.blocksRaycasts = CanInteract;
    }

    private void SetPanelHidden()
    {
        _isPanelVisible = false;
        if (panelGroup != null)
        {
            panelGroup.alpha = 0f;
            panelGroup.blocksRaycasts = false;
            panelGroup.interactable = false;
        }

        if (panel != null)
            panel.anchoredPosition = _panelRestingPosition + Vector2.down * panelSlideDistance;
    }

    private void PlayPanel(bool show, float delay)
    {
        if (show == _isPanelVisible && _panelTween == null)
        {
            // A camera transition may already have faded the last card out.
            if (!show && !_isRunning)
                ShowCompletionNotice();
            return;
        }

        _isPanelVisible = show;
        _panelTween?.Kill();

        Vector2 target = show ? _panelRestingPosition : _panelRestingPosition + Vector2.down * panelSlideDistance;
        _panelTween = DOTween.Sequence().SetUpdate(useUnscaledTime).SetLink(gameObject).SetDelay(delay);
        if (panelGroup != null)
            _panelTween.Join(panelGroup.DOFade(show ? 1f : 0f, panelFadeDuration).SetEase(show ? Ease.OutQuad : Ease.InQuad));
        if (panel != null)
            _panelTween.Join(panel.DOAnchorPos(target, panelFadeDuration).SetEase(show ? Ease.OutCubic : Ease.InCubic));

        _panelTween.OnComplete(_isRunning ? _clearPanelTween : ShowCompletionNotice);
        if (cameraSwitcher != null) cameraSwitcher.HoldInputDuring(_panelTween);
        RefreshInput();
    }

    private void ClearPanelTween()
    {
        _panelTween = null;
        RefreshInput();
    }

    private void ShowCompletionNotice()
    {
        if (completionNotice == null)
        {
            Deactivate();
            return;
        }

        // The confirmation is passive. Navigation and replay remain available while it fades.
        completionNotice.alpha = 0f;
        completionNotice.gameObject.SetActive(true);
        _panelTween = DOTween.Sequence().SetUpdate(useUnscaledTime).SetLink(gameObject)
            .Append(completionNotice.DOFade(1f, 0.16f))
            .AppendInterval(1.6f)
            .Append(completionNotice.DOFade(0f, 0.24f))
            .OnComplete(_deactivate);
    }

    private void Deactivate()
    {
        _panelTween = null;
        gameObject.SetActive(false);
    }

    private void StartListening()
    {
        if (cameraSwitcher != null)
        {
            cameraSwitcher.OnCameraChanged.AddListener(HandleCameraChanged);
            cameraSwitcher.InputLockChanged += RefreshInput;
        }
        UIModalTracker.AnyOpenChanged += _modalChanged;
#if UNITY_EDITOR
        data.Changed += RefreshFromData;
#endif
    }

    private void StopListening()
    {
        if (cameraSwitcher != null)
        {
            cameraSwitcher.OnCameraChanged.RemoveListener(HandleCameraChanged);
            cameraSwitcher.InputLockChanged -= RefreshInput;
        }
        UIModalTracker.AnyOpenChanged -= _modalChanged;
#if UNITY_EDITOR
        if (data != null)
            data.Changed -= RefreshFromData;
#endif
    }

    private void RefreshFromData()
    {
        if (!_isRunning || _isWaitingForTransition || data.Steps.Count == 0)
            return;

        _highlightHex = ColorUtility.ToHtmlStringRGB(data.InstructionHighlightColor);
        UIBinding.SetText(eyebrowText, data.Eyebrow);
        UIBinding.SetText(totalStepsText, "/ " + data.Steps.Count.ToString("00"));
        if (_stepIndex >= 0)
        {
            _stepIndex = Mathf.Min(_stepIndex, data.Steps.Count - 1);
            BindStep();
        }
    }
}

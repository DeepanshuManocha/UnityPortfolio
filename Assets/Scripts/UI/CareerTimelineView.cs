using System;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>The wall poster is a tap target only while the Career camera is settled.</summary>
[DisallowMultipleComponent]
public sealed class CareerTimelineView : MonoBehaviour, ICameraSwipeSurface,
    IPointerClickHandler, IBeginDragHandler, IDragHandler
{
    [Serializable]
    private class Milestone
    {
        public string dates;
        public string role;
        [TextArea(2, 4)] public string description;
        public Color accent;
        public UnityEngine.UI.Button tab;
        public GameObject selection;
    }

    [Header("Poster")]
    [SerializeField] private CameraSwitcher switcher;
    [SerializeField] private CinemachineCamera careerCamera;
    [SerializeField] private UnityEngine.UI.Image surface;
    [SerializeField] private GameObject expandHint;

    [Header("Reader")]
    [SerializeField] private GameObject reader;
    [SerializeField] private UnityEngine.UI.Button close;
    [SerializeField] private UnityEngine.UI.Button backdrop;
    [SerializeField] private UnityEngine.UI.Button previous;
    [SerializeField] private UnityEngine.UI.Button next;
    [SerializeField] private TMP_Text dates;
    [SerializeField] private TMP_Text role;
    [SerializeField] private TMP_Text description;
    [SerializeField] private TMP_Text counter;
    [SerializeField] private Milestone[] milestones;

    private CinemachineBrain _brain;
    private int _index;
    public bool IsOpen { get; private set; }
    public int CurrentMilestone => _index;

    private void Awake()
    {
        _brain = FindAnyObjectByType<CinemachineBrain>();
        reader.SetActive(false);
        UIButtonHover.Attach(close);
        UIButtonHover.Attach(previous);
        UIButtonHover.Attach(next);
        close.onClick.AddListener(Close);
        backdrop.onClick.AddListener(Close);
        previous.onClick.AddListener(() => SelectMilestone(_index - 1));
        next.onClick.AddListener(() => SelectMilestone(_index + 1));
        for (int i = 0; i < milestones.Length; i++)
        {
            int index = i;
            UIButtonHover.Attach(milestones[i].tab);
            milestones[i].tab.onClick.AddListener(() => SelectMilestone(index));
        }
    }

    private void OnEnable()
    {
        switcher.InputLockChanged += RefreshPoster;
        UIModalTracker.AnyOpenChanged += OnModalChanged;
        RefreshPoster();
    }

    private void OnDisable()
    {
        if (switcher != null) switcher.InputLockChanged -= RefreshPoster;
        UIModalTracker.AnyOpenChanged -= OnModalChanged;
        Close();
        surface.raycastTarget = false;
        expandHint.SetActive(false);
    }

    private void OnModalChanged(bool _) => RefreshPoster();

    private bool CanOpen => isActiveAndEnabled && switcher.CurrentCamera == careerCamera &&
                            !switcher.IsInputLocked && !UIModalTracker.IsAnyOpen && !IsOpen &&
                            _brain != null && !_brain.IsBlending && ReferenceEquals(_brain.ActiveVirtualCamera, careerCamera);

    private void RefreshPoster()
    {
        bool ready = CanOpen;
        surface.raycastTarget = ready;
        expandHint.SetActive(ready);
    }

    // Input can unlock one frame before Cinemachine starts a blend. Recheck after camera updates.
    private void LateUpdate()
    {
        if (switcher.CurrentCamera == careerCamera && surface.raycastTarget != CanOpen)
            RefreshPoster();
    }

    // Give drags to the camera. Releasing a drag must never open the poster.
    public void OnBeginDrag(PointerEventData eventData) => eventData.eligibleForClick = false;
    public void OnDrag(PointerEventData eventData) { }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!CanOpen || eventData.button != PointerEventData.InputButton.Left || eventData.dragging) return;
        var rect = surface.rectTransform;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
            rect, eventData.pressPosition, eventData.pressEventCamera, out Vector2 point)) return;

        // Each printed column opens its own milestone. The header starts at the first one.
        Vector2 uv = Rect.PointToNormalized(rect.rect, point);
        int index = uv.y > 0.80f || uv.y < 0.09f ? 0 :
            Mathf.FloorToInt(Mathf.InverseLerp(0.03f, 0.97f, uv.x) * milestones.Length);
        Open(Mathf.Min(index, milestones.Length - 1));
    }

    public void Open(int index)
    {
        if (!CanOpen || index < 0 || index >= milestones.Length) return;
        IsOpen = true;
        UIModalTracker.NotifyOpened();
        reader.SetActive(true);
        SelectMilestone(index);
    }

    public void SelectMilestone(int index)
    {
        if (!IsOpen || index < 0 || index >= milestones.Length) return;
        _index = index;
        Milestone item = milestones[index];
        dates.text = item.dates;
        dates.color = item.accent;
        role.text = item.role;
        description.text = item.description;
        counter.text = $"{index + 1:00} / {milestones.Length:00}";
        previous.interactable = index > 0;
        next.interactable = index < milestones.Length - 1;
        for (int i = 0; i < milestones.Length; i++)
            milestones[i].selection.SetActive(i == index);
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        reader.SetActive(false);
        UIModalTracker.NotifyClosed();
    }

    private void Update()
    {
        if (!IsOpen || Keyboard.current == null) return;
        var keyboard = Keyboard.current;
        if (keyboard.escapeKey.wasPressedThisFrame) Close();
        else if (keyboard.leftArrowKey.wasPressedThisFrame) SelectMilestone(_index - 1);
        else if (keyboard.rightArrowKey.wasPressedThisFrame) SelectMilestone(_index + 1);
    }
}

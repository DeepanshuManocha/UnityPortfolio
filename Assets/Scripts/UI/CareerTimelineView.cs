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
        public TMP_Text tabLabel;
        public Color accent;
        public UnityEngine.UI.Button tab;
        public GameObject selection;
    }

    [Header("Poster")]
    [SerializeField] private CareerJourneyPoster poster;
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
    [SerializeField] private TMP_Text company;
    [SerializeField] private TMP_Text counter;
    [SerializeField] private Milestone[] milestones;

    private CinemachineBrain _brain;
    private int _index;
    public bool IsOpen { get; private set; }
    public int CurrentMilestone => _index;

    private int Count => poster != null && poster.Data != null
        ? Mathf.Min(milestones.Length, poster.Data.Milestones.Count) : 0;

    private void Awake()
    {
        _brain = FindAnyObjectByType<CinemachineBrain>();
        reader.SetActive(false);
        var expand = expandHint.GetComponent<UnityEngine.UI.Button>();
        UIButtonHover.Attach(expand);
        expand.onClick.AddListener(() => Open(0));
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
#if UNITY_EDITOR
        if (poster != null) poster.Refreshed += RefreshContent;
#endif
        RefreshContent();
        switcher.InputLockChanged += RefreshPoster;
        UIModalTracker.AnyOpenChanged += OnModalChanged;
        RefreshPoster();
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        if (poster != null) poster.Refreshed -= RefreshContent;
#endif
        if (switcher != null) switcher.InputLockChanged -= RefreshPoster;
        UIModalTracker.AnyOpenChanged -= OnModalChanged;
        Close();
        surface.raycastTarget = false;
        expandHint.SetActive(false);
    }

    private void RefreshContent()
    {
        int count = Count;
        for (int i = 0; i < milestones.Length; i++)
        {
            var item = milestones[i];
            item.tab.gameObject.SetActive(i < count);
            if (i < count) item.tabLabel.text = poster.Data.Milestones[i].TabLabel;
        }
        if (!IsOpen) return;
        if (count == 0) Close();
        else SelectMilestone(Mathf.Min(_index, count - 1));
    }

    private void OnModalChanged(bool _) => RefreshPoster();

    private bool CanOpen => isActiveAndEnabled && Count > 0 && switcher.CurrentCamera == careerCamera &&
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
        if (!CanOpen || index < 0 || index >= Count) return;
        IsOpen = true;
        UIModalTracker.NotifyOpened();
        reader.SetActive(true);
        SelectMilestone(index);
    }

    // The wall can use line breaks for narrow columns. Let the reader wrap naturally.
    private static string ReaderText(string value) =>
        (value ?? string.Empty).Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Trim();

    public void SelectMilestone(int index)
    {
        if (!IsOpen || index < 0 || index >= Count) return;
        _index = index;
        var entry = poster.Data.Milestones[index];
        dates.text = entry.Dates;
        dates.color = milestones[index].accent;
        role.text = ReaderText(entry.Role);
        description.text = ReaderText(entry.MilestoneDetail);
        company.text = ReaderText(entry.Company);
        counter.text = $"{index + 1:00} / {Count:00}";
        previous.interactable = index > 0;
        next.interactable = index < Count - 1;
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

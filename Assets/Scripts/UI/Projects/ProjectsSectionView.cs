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
/// Binds <see cref="ProjectsSectionData"/> to the Projects UI and owns the filter + page state.
/// All working lists are reused, so filtering and paging don't allocate after warm-up.
/// </summary>
[DisallowMultipleComponent]
public class ProjectsSectionView : MonoBehaviour
{
    private const int AllFilterIndex = 0;

    [Header("Content")]
    [SerializeField] private ProjectsSectionData data;

    [Header("Header")]
    [SerializeField] private TMP_Text titleHighlightText;
    [SerializeField] private Color filterAccent = new Color32(98, 241, 228, 255);

    [Header("Filters")]
    [SerializeField] private UIItemViewList<UIOptionModel, UIOptionButtonView> filters;

    [Header("Projects")]
    [SerializeField] private UIItemViewList<ProjectCardModel, ProjectCardView> cards;
    [Tooltip("Shown instead of the cards when the selected filter has no projects.")]
    [SerializeField] private TMP_Text emptyStateText;
    [Tooltip("Faded out and back in when the page or filter changes.")]
    [SerializeField] private CanvasGroup cardsGroup;

    [Header("Pagination")]
    [Tooltip("Kept active so the row always reserves its space; its buttons are concealed when there's only one page. " +
             "Defaults to the Previous button's parent.")]
    [SerializeField] private GameObject paginationRoot;
    [SerializeField] private UIItemViewList<UIOptionModel, UIOptionButtonView> pages;
    [SerializeField] private Button previousButton;
    [SerializeField] private Button nextButton;
    [SerializeField] private Color pageAccentColor = new(0.23f, 0.51f, 0.96f, 1f);

    [Header("Page Transition")]
    [SerializeField, Min(0f)] private float transitionDuration = 0.3f;
    [SerializeField] private bool useUnscaledTime;

    [Header("Events")]
    [SerializeField] private UnityEvent<ProjectData> projectSelected;

    private readonly List<ProjectData> _filteredProjects = new();
    private readonly List<UIOptionModel> _filterModels = new();
    private readonly List<ProjectCardModel> _cardModels = new();
    private readonly List<UIOptionModel> _pageModels = new();

    private Action<int> _filterClicked;
    private Action<int> _pageClicked;
    private Action<ProjectData> _cardSelected;
    private TweenCallback _bindCards;
    private TweenCallback _clearTransition;

    private ProjectsSectionData _boundData;
    private Sequence _transition;
    private UISectionReveal _reveal;
    private InputAction _moveFocus;
    private readonly List<Button> _tabOrder = new();
    private static bool _projectOpened;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetProjectSession() => _projectOpened = false;

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern int PortfolioProjectHintDismissed();
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern void PortfolioDismissProjectHint();
#endif

    private bool CanInteract => isActiveAndEnabled && _transition == null && !UIModalTracker.IsAnyOpen &&
                                (_reveal == null || _reveal.CanInteract);
    private int _filterIndex = AllFilterIndex;
    private int _pageIndex;
    private int _pageCount = 1;

    public ProjectsSectionData Data => data;
    public ProjectCategory SelectedCategory => GetCategory(_filterIndex);
    public int PageIndex => _pageIndex;
    public int PageCount => _pageCount;
    public UnityEvent<ProjectData> ProjectSelected => projectSelected;

    private void Awake()
    {
        TryGetComponent(out _reveal);
        _moveFocus = new InputAction("Browse projects", InputActionType.Button, "<Keyboard>/tab");
        _moveFocus.performed += MoveFocus;
#if UNITY_WEBGL && !UNITY_EDITOR
        _projectOpened |= PortfolioProjectHintDismissed() != 0;
#endif
        UIButtonHover.Attach(previousButton);
        UIButtonHover.Attach(nextButton);
        if (previousButton != null)
            previousButton.onClick.AddListener(PreviousPage);
        if (nextButton != null)
            nextButton.onClick.AddListener(NextPage);
    }

    // Only the original first card gets the hint. The pool reuses that slot on other pages.
    private void OnCanvasGroupChanged() => RefreshIntroCue();

    private void RefreshIntroCue()
    {
        if (_reveal == null || cards == null || cards.Views.Count == 0) return;
        ProjectCardView first = cards.Views[0];
        if (first == null) return;
        first.SetIntroCue(!_projectOpened && _filterIndex == AllFilterIndex &&
                          _pageIndex == 0 && _cardModels.Count > 0 && CanInteract);
    }

    private void OnDestroy()
    {
        _moveFocus?.Dispose();
        if (previousButton != null)
            previousButton.onClick.RemoveListener(PreviousPage);
        if (nextButton != null)
            nextButton.onClick.RemoveListener(NextPage);
    }

    private void OnEnable()
    {
        _moveFocus?.Enable();
        SubscribeToData();
        if (_boundData != data)
            Refresh();
    }

    private void OnDisable()
    {
        _moveFocus?.Disable();
        UnsubscribeFromData();
        KillTransition();
        RefreshIntroCue();
    }

    // Start with a card so keyboard users can enter the gallery even with no initial selection.
    private void MoveFocus(InputAction.CallbackContext context)
    {
        if (!CanInteract || EventSystem.current == null) return;
        _tabOrder.Clear();
        foreach (var card in cards.Views) AddIfAvailable(card);
        AddIfAvailable(previousButton);
        foreach (var page in pages.Views) AddIfAvailable(page);
        AddIfAvailable(nextButton);
        foreach (var filter in filters.Views) AddIfAvailable(filter);
        int count = _tabOrder.Count;
        if (count == 0) return;
        var selected = EventSystem.current.currentSelectedGameObject;
        bool reverse = Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
        int index = selected == null ? -1 : _tabOrder.IndexOf(selected.GetComponent<Button>());
        if (index < 0 && reverse) index = 0;
        _tabOrder[(index + count + (reverse ? -1 : 1)) % count].Select();
    }

    private void AddIfAvailable(Component item)
    {
        if (item != null && item.TryGetComponent(out Button button) &&
            button.isActiveAndEnabled && button.IsInteractable())
            _tabOrder.Add(button);
    }

    public void SetData(ProjectsSectionData newData)
    {
        if (newData == data)
            return;

        UnsubscribeFromData();
        data = newData;
        SubscribeToData();
        _filterIndex = AllFilterIndex;
        _pageIndex = 0;
        Refresh();
    }

    [ContextMenu("Refresh")]
    public void Refresh()
    {
        _boundData = data;
        if (data == null)
        {
            Debug.LogWarning($"{nameof(ProjectsSectionView)} on '{name}' has no {nameof(ProjectsSectionData)}.", this);
            return;
        }

        EnsureCallbacks();
        KillTransition();

        UIBinding.SetText(titleHighlightText, data.TitleHighlight);

        if (!IsAvailableFilter(_filterIndex))
        {
            _filterIndex = AllFilterIndex;
            _pageIndex = 0;
        }
        RebuildFilteredProjects();
        BindFilters();
        BindPagination();
        BindCards();
    }

    /// <param name="filterIndex">0 = All, then one per category in data order.</param>
    public void SelectFilter(int filterIndex)
    {
        if (!CanInteract || data == null || filterIndex == _filterIndex || !IsAvailableFilter(filterIndex))
            return;

        _filterIndex = filterIndex;
        _pageIndex = 0;
        RebuildFilteredProjects();
        BindFilters();
        TransitionToPage(0);
    }

    public void ShowPage(int pageIndex)
    {
        if (!CanInteract || data == null || pageIndex == _pageIndex || pageIndex < 0 || pageIndex >= _pageCount)
            return;

        TransitionToPage(pageIndex);
    }

    public void NextPage()
    {
        ShowPage(_pageIndex + 1);
    }

    public void PreviousPage()
    {
        ShowPage(_pageIndex - 1);
    }

    // The detail panel follows the current filter, including cards on other pages.
    internal bool ContainsProject(ProjectData project) => _filteredProjects.Contains(project);

    internal ProjectData AdjacentProject(ProjectData current, bool forward)
    {
        int index = _filteredProjects.IndexOf(current);
        if (index < 0) return null;

        int count = _filteredProjects.Count;
        int step = forward ? 1 : -1;
        for (int offset = 1; offset < count; offset++)
        {
            ProjectData candidate = _filteredProjects[(index + offset * step + count) % count];
            if (candidate != current && IsVisible(candidate)) return candidate;
        }
        return null;
    }

    private void EnsureCallbacks()
    {
        _filterClicked ??= SelectFilter;
        _pageClicked ??= ShowPage;
        _cardSelected ??= HandleCardSelected;
        _bindCards ??= BindCards;
        _clearTransition ??= () =>
        {
            _transition = null;
            RefreshIntroCue();
        };
    }

    private void TransitionToPage(int pageIndex)
    {
        _pageIndex = pageIndex;
        BindPagination();
        KillTransition();

        if (cardsGroup == null || transitionDuration <= 0f || !Application.isPlaying)
        {
            BindCards();
            return;
        }

        float halfDuration = transitionDuration * 0.5f;
        // Lifetime is managed by KillTransition (not SetLink) so an interrupted fade still binds its cards.
        _transition = DOTween.Sequence().SetUpdate(useUnscaledTime);
        RefreshIntroCue();
        _transition.Append(cardsGroup.DOFade(0f, halfDuration).SetEase(Ease.InQuad));
        _transition.AppendCallback(_bindCards);
        _transition.Append(cardsGroup.DOFade(1f, halfDuration).SetEase(Ease.OutQuad));
        _transition.OnComplete(_clearTransition);
        if (_reveal != null) _reveal.HoldInputDuring(_transition);
    }

    private void KillTransition()
    {
        if (_transition == null)
            return;

        // Completing (rather than just killing) runs the pending card bind and restores full alpha.
        Sequence transition = _transition;
        _transition = null;
        transition.Kill(true);
        if (cardsGroup != null)
            cardsGroup.alpha = 1f;
    }

    private void RebuildFilteredProjects()
    {
        _filteredProjects.Clear();
        ProjectCategory category = GetCategory(_filterIndex);
        IReadOnlyList<ProjectData> projects = data.Projects;
        for (int i = 0; i < projects.Count; i++)
        {
            ProjectData project = projects[i];
            if (IsVisible(project) && project.IsInCategory(category))
                _filteredProjects.Add(project);
        }

        int perPage = Mathf.Max(1, data.ProjectsPerPage);
        _pageCount = Mathf.Max(1, Mathf.CeilToInt(_filteredProjects.Count / (float)perPage));
        _pageIndex = Mathf.Clamp(_pageIndex, 0, _pageCount - 1);
    }

    private bool IsAvailableFilter(int index)
    {
        if (index == AllFilterIndex) return true;
        ProjectCategory category = GetCategory(index);
        return category != null && CountProjects(category) > 0;
    }

    private void BindFilters()
    {
        _filterModels.Clear();
        _filterModels.Add(CreateFilterModel(AllFilterIndex, data.AllLabel));

        IReadOnlyList<ProjectCategory> categories = data.Categories;
        for (int i = 0; i < categories.Count; i++)
        {
            ProjectCategory category = categories[i];
            if (category == null) continue;
            int count = CountProjects(category);
            // Keep the original data index even when a category in the middle is empty.
            if (count > 0)
                _filterModels.Add(CreateFilterModel(i + 1, category.DisplayName));
        }

        filters.Bind(_filterModels);
    }

    private UIOptionModel CreateFilterModel(int index, string label)
    {
        return new UIOptionModel(index, label, filterAccent, index == _filterIndex, _filterClicked);
    }

    private void BindCards()
    {
        _cardModels.Clear();
        int perPage = Mathf.Max(1, data.ProjectsPerPage);
        int start = _pageIndex * perPage;
        int end = Mathf.Min(start + perPage, _filteredProjects.Count);
        for (int i = start; i < end; i++)
            _cardModels.Add(new ProjectCardModel(_filteredProjects[i], _cardSelected));

        cards.Bind(_cardModels);
        RefreshIntroCue();
        UIBinding.SetText(emptyStateText, _filteredProjects.Count == 0 ? data.EmptyMessage : null);
    }

    private void BindPagination()
    {
        bool hasMultiplePages = _pageCount > 1;
        SetPaginationVisible(hasMultiplePages);
        if (!hasMultiplePages)
            return;

        _pageModels.Clear();
        for (int i = 0; i < _pageCount; i++)
            _pageModels.Add(new UIOptionModel(i, (i + 1).ToString(), pageAccentColor, i == _pageIndex, _pageClicked));

        pages.Bind(_pageModels);

        if (previousButton != null)
            previousButton.interactable = _pageIndex > 0;
        if (nextButton != null)
            nextButton.interactable = _pageIndex < _pageCount - 1;
    }

    /// <summary>
    /// Conceals the pagination buttons (CanvasGroup) instead of deactivating them, so the row keeps its height and
    /// the cards above don't resize between one-page and multi-page filters. The row itself is left to the
    /// section reveal, which animates its CanvasGroup.
    /// </summary>
    private void SetPaginationVisible(bool isVisible)
    {
        if (paginationRoot == null && previousButton != null && previousButton.transform.parent != null)
            paginationRoot = previousButton.transform.parent.gameObject;
        UIBinding.SetActive(paginationRoot, true);

        UIBinding.SetConcealed(previousButton, !isVisible);
        UIBinding.SetConcealed(nextButton, !isVisible);
        UIBinding.SetConcealed(pages.Container, !isVisible);
    }

    private int CountProjects(ProjectCategory category)
    {
        int count = 0;
        IReadOnlyList<ProjectData> projects = data.Projects;
        for (int i = 0; i < projects.Count; i++)
        {
            if (IsVisible(projects[i]) && projects[i].IsInCategory(category))
                count++;
        }

        return count;
    }

    private ProjectCategory GetCategory(int filterIndex)
    {
        if (data == null || filterIndex <= AllFilterIndex || filterIndex > data.Categories.Count)
            return null;

        return data.Categories[filterIndex - 1];
    }

    private void HandleCardSelected(ProjectData project)
    {
        if (!CanInteract || !IsVisible(project) || !_filteredProjects.Contains(project)) return;
        if (!_projectOpened)
        {
            _projectOpened = true;
            RefreshIntroCue();
#if UNITY_WEBGL && !UNITY_EDITOR
            PortfolioDismissProjectHint();
#endif
        }
        projectSelected?.Invoke(project);
    }

    private static bool IsVisible(ProjectData project)
    {
        return project != null && !project.IsHidden;
    }

    private void SubscribeToData()
    {
#if UNITY_EDITOR
        if (data != null)
            data.Changed += Refresh;
#endif
    }

    private void UnsubscribeFromData()
    {
#if UNITY_EDITOR
        if (data != null)
            data.Changed -= Refresh;
#endif
    }
}

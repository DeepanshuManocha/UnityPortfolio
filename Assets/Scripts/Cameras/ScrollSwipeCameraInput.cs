using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Scripting;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

/// <summary>Receives taps while leaving vertical swipes available for room navigation.</summary>
public interface ICameraSwipeSurface { }

[RequireComponent(typeof(CameraSwitcher))]
public class ScrollSwipeCameraInput : MonoBehaviour
{
    [Header("Target")]
    [SerializeField] private CameraSwitcher switcher;

    [Header("Mouse Scroll")]
    [Tooltip("Minimum absolute scroll Y delta to register a step.")]
    [SerializeField] private float scrollThreshold = 0.1f;

    [Header("Touch Swipe")]
    [Tooltip("Minimum vertical swipe distance in pixels at 1080p.")]
    [SerializeField] private float swipeThreshold = 75f;

    [Header("WebGL Navigation")]
    [Tooltip("Show touch buttons when there is room outside the canvas. Turning this off keeps swipe and scroll navigation enabled.")]
    [SerializeField] private bool showTouchNavigationButtons = true;

    private readonly List<RaycastResult> _hits = new();
    private PointerEventData _pointer;
    private EventSystem _eventSystem;
    private bool _swipeTracking;
    private int _finger;
    private Vector2 _swipeStart;
    private bool HasSwiped { get; set; }

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern int PortfolioRoomHasTouch();
    [DllImport("__Internal")] private static extern void PortfolioRoomState(
        string receiver, int index, int count, int canGoBack, int locked, int hidden, int hasSwiped);
    public static bool UsesTouch => PortfolioRoomHasTouch() != 0;
#else
    public static bool UsesTouch => Application.isMobilePlatform || Touchscreen.current != null;
#endif

    private void Reset()
    {
        switcher = GetComponent<CameraSwitcher>();
    }

    private void Awake()
    {
        if (switcher == null) switcher = GetComponent<CameraSwitcher>();
    }

    private void OnEnable()
    {
        switcher.InputLockChanged += PublishNavigation;
        UIModalTracker.AnyOpenChanged += OnModalChanged;
        PublishNavigation();
    }

    private void OnDisable()
    {
        _swipeTracking = false;
        switcher.InputLockChanged -= PublishNavigation;
        UIModalTracker.AnyOpenChanged -= OnModalChanged;
        PublishNavigation();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) _swipeTracking = false;
    }

    private void OnModalChanged(bool _) => PublishNavigation();

    private void PublishNavigation()
    {
        if (switcher.IsInputLocked) _swipeTracking = false;
#if UNITY_WEBGL && !UNITY_EDITOR
        if (!UsesTouch || switcher.CurrentIndex < 0) return;
        bool hidden = !showTouchNavigationButtons || !isActiveAndEnabled || UIModalTracker.IsAnyOpen;
        PortfolioRoomState(gameObject.name, switcher.CurrentIndex, switcher.Count,
            switcher.CurrentIndex > 0 || switcher.LoopBackwards ? 1 : 0,
            switcher.IsInputLocked ? 1 : 0, hidden ? 1 : 0, HasSwiped ? 1 : 0);
#endif
    }

    // Called by the WebGL template. Unity remains authoritative during blends and modals.
    [Preserve]
    public void NavigateRoom(int direction)
    {
        if (showTouchNavigationButtons) TryNavigate(direction);
    }

    private bool TryNavigate(int direction)
    {
        if (!isActiveAndEnabled || switcher.IsInputLocked || UIModalTracker.IsAnyOpen) return false;
        if (direction == 1) return switcher.Next();
        return direction == -1 && switcher.Previous();
    }

    private void Update()
    {
        // Drop all input while a transition is in flight. While locked we also
        // reset swipe tracking so the finger has to lift and re-press to switch again.
        if (switcher.IsInputLocked)
        {
            _swipeTracking = false;
            return;
        }

        if (HandleScroll()) return;
        HandleTouchSwipe();
    }

    private bool HandleScroll()
    {
        var mouse = Mouse.current;
        if (mouse == null) return false;

        float scrollY = mouse.scroll.ReadValue().y;
        if (Mathf.Abs(scrollY) < scrollThreshold) return false;

        // Scroll wheel DOWN (negative) -> Next, wheel UP (positive) -> Previous.
        if (scrollY < 0f) switcher.Next();
        else switcher.Previous();
        return true;
    }

    private void HandleTouchSwipe()
    {
        var touchscreen = Touchscreen.current;
        if (touchscreen == null)
        {
            _swipeTracking = false;
            return;
        }

        var primary = touchscreen.primaryTouch;
        var phase = primary.phase.ReadValue();
        if (!_swipeTracking && phase != TouchPhase.Began) return;
        int id = primary.touchId.ReadValue();
        foreach (var touch in touchscreen.touches)
        {
            if (touch.press.isPressed && touch.touchId.ReadValue() != id)
            {
                _swipeTracking = false;
                return;
            }
        }

        HandleTouch(phase, id, primary.position.ReadValue());
    }

    private void HandleTouch(TouchPhase phase, int id, Vector2 position)
    {
        if (phase == TouchPhase.Began)
        {
            _swipeTracking = !StartedOnControl(position);
            _swipeStart = position;
            _finger = id;
            return;
        }

        if (!_swipeTracking || id != _finger || phase == TouchPhase.Canceled || phase == TouchPhase.None)
        {
            _swipeTracking = false;
            return;
        }

        Vector2 delta = position - _swipeStart;
        float x = Mathf.Abs(delta.x);
        float y = Mathf.Abs(delta.y);
        float minimum = swipeThreshold * Mathf.Clamp(Screen.height / 1080f, 0.45f, 2f);
        if (x >= minimum && x > y) _swipeTracking = false;
        if (phase != TouchPhase.Ended) return;

        // Commit only on release. A cancelled swipe or a sideways drag never changes rooms.
        bool vertical = _swipeTracking && y >= minimum && y > x * 1.25f;
        _swipeTracking = false;
        // On unlock the page can dim its hints, but only if this swipe actually moved the camera.
        if (vertical && TryNavigate(delta.y > 0f ? 1 : -1))
            HasSwiped = true;
    }

    private bool StartedOnControl(Vector2 position)
    {
        var current = EventSystem.current;
        if (current == null) return false;
        if (_eventSystem != current)
        {
            _eventSystem = current;
            _pointer = new PointerEventData(current);
        }
        _pointer.Reset();
        _pointer.position = position;
        current.RaycastAll(_pointer, _hits);
        if (_hits.Count == 0) return false;
        var target = _hits[0].gameObject;
        _hits.Clear();
        // A button on a swipeable poster can receive taps without blocking room swipes.
        if (target.GetComponentInParent<ICameraSwipeSurface>() != null) return false;
        return ExecuteEvents.GetEventHandler<IPointerClickHandler>(target) != null ||
               ExecuteEvents.GetEventHandler<IPointerDownHandler>(target) != null ||
               ExecuteEvents.GetEventHandler<IDragHandler>(target) != null;
    }
}

using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif
using UnityEngine.UI;

/// <summary>Pointer feedback for visible buttons. Their original hit area stays clickable.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Button))]
public sealed class UIButtonHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    internal const float Scale = 0.96f;
    internal const float Duration = 0.18f;

    private Button _button;
    private RectTransform _visual;
    private Graphic _hit;
    private Vector3 _restScale;
    private Vector4 _restPadding;
    private Coroutine _motion;
    private bool _inside;

    internal static void Attach(Button button, RectTransform visual = null, Graphic hitArea = null)
    {
        if (button == null) return;
        if (!button.TryGetComponent(out UIButtonHover hover))
            hover = button.gameObject.AddComponent<UIButtonHover>();
        hover._button = button;
        hover._visual = visual != null ? visual : (RectTransform)button.transform;
        hover._hit = hitArea != null ? hitArea : button.targetGraphic;
    }

    internal static bool IsTouch(PointerEventData data)
    {
#if ENABLE_INPUT_SYSTEM
        return data is ExtendedPointerEventData input && input.pointerType == UIPointerType.Touch;
#else
        return data.pointerId >= 0;
#endif
    }

    public void OnPointerEnter(PointerEventData data)
    {
        if (IsTouch(data) || !_button.isActiveAndEnabled || !_button.IsInteractable()) return;
        _inside = true;
        if (_motion != null) return;
        _restScale = _visual.localScale;
        if (_hit != null) _restPadding = _hit.raycastPadding;
        _motion = StartCoroutine(Animate());
    }

    public void OnPointerExit(PointerEventData data)
    {
        if (!IsTouch(data)) _inside = false;
    }

    // Only the hovered button needs to watch for a change of interactability.
    private IEnumerator Animate()
    {
        float progress = 0f;
        do
        {
            if (!_button.isActiveAndEnabled || !_button.IsInteractable()) _inside = false;
            float next = Mathf.MoveTowards(progress, _inside ? 1f : 0f, Time.unscaledDeltaTime / Duration);
            if (next != progress) Apply(Mathf.SmoothStep(1f, Scale, next));
            progress = next;
            yield return null;
        }
        while (_inside || progress > 0f);
        _motion = null;
    }

    private void Apply(float scale)
    {
        _visual.localScale = _restScale * scale;
        if (_hit == null) return;

        // Negative raycast padding compensates for the scale, including corner pivots.
        RectTransform rect = _hit.rectTransform;
        Vector2 pivot = rect.InverseTransformPoint(_visual.position);
        Rect bounds = rect.rect;
        Vector4 edges = new(bounds.xMin - pivot.x, bounds.yMin - pivot.y,
                            pivot.x - bounds.xMax, pivot.y - bounds.yMax);
        _hit.raycastPadding = _restPadding + (edges + _restPadding) * (1f / scale - 1f);
    }

    // WebGL validates the release against the same rectangle as Unity, even at the edges.
    internal static void GetHitCorners(RectTransform target, Vector3[] corners)
    {
        target.GetWorldCorners(corners);
        if (!target.TryGetComponent(out UIButtonHover hover) || hover._motion == null ||
            hover._visual != target) return;

        float correction = hover._restScale.x / target.localScale.x;
        for (int i = 0; i < 4; i++)
            corners[i] = target.position + (corners[i] - target.position) * correction;
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) _inside = false;
    }

    private void OnDisable()
    {
        _inside = false;
        if (_motion == null) return;
        StopCoroutine(_motion);
        _motion = null;
        if (_visual != null) _visual.localScale = _restScale;
        if (_hit != null) _hit.raycastPadding = _restPadding;
    }
}

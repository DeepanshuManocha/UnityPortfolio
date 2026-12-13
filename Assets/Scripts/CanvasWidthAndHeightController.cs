using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasScaler))]
public class CanvasWidthAndHeightController : UIBehaviour
{
    private CanvasScaler _canvasScaler;
    private Vector2Int _lastSize;

    protected override void OnEnable()
    {
        base.OnEnable();
        _canvasScaler = GetComponent<CanvasScaler>();
        UpdateCanvasScaler();
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        if (isActiveAndEnabled && (_lastSize.x != Screen.width || _lastSize.y != Screen.height))
            UpdateCanvasScaler();
    }

    public void UpdateCanvasScaler()
    {
        if (!_canvasScaler || Screen.width <= 0 || Screen.height <= 0) return;
        _lastSize = new Vector2Int(Screen.width, Screen.height);
        _canvasScaler.matchWidthOrHeight = CalculateMatchFloatValue();
    }

    public float CalculateMatchFloatValue()
    {
        // Keep the original tablet, desktop and wide phone breakpoints.
        float value = (float)Screen.width / Screen.height - 1f;
        if (value < 0.35f) return 0f;
        if (value > 0.85f) return 1f;
        return value;
    }
}

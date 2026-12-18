using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Samples the five-stop guide within the moving chapter header.</summary>
[DisallowMultipleComponent]
public sealed class OnboardingTrailView : MonoBehaviour
{
    public enum Guide { Vegeta, Beru, Ichigo }

    [Serializable]
    private struct Look
    {
        public Sprite sprite;
        public Color primary;
        public Color secondary;
        [Tooltip("Leave alpha at zero to use the trail colours automatically, or choose a custom flag colour.")]
        public Color flagColor;
    }

    [Header("Tour guide")]
    [SerializeField] private Guide character;
    [SerializeField] private OnboardingTrailGraphic.Style trail = OnboardingTrailGraphic.Style.Lightning;
    [SerializeField, Range(64f, 136f)] private float guideSize = 109.44f;
    [Tooltip("Travel time in seconds during a two-second camera blend.")]
    [SerializeField, Range(0.25f, 0.8f)] private float travelTime = 0.56f;
    [Tooltip("How long the trail lingers after landing, in seconds.")]
    [SerializeField, Range(0.1f, 0.65f)] private float trailFade = 0.44f;
    [Header("Character sprites and trail colours")]
    [SerializeField] private Look vegeta;
    [SerializeField] private Look beru;
    [SerializeField] private Look ichigo;

    [Header("Route")]
    [SerializeField] private RectTransform track;
    [SerializeField] private Image portrait;
    [SerializeField] private Image underline;
    [SerializeField] private OnboardingTrailGraphic effect;
    [SerializeField] private Button[] stops;
    [SerializeField] private Image[] markers;
    [SerializeField] private Sprite gem;
    [SerializeField] private Sprite flag;
    [SerializeField] private Image pennant;

    private const float LaunchTime = 0.7f;
    private const float GuideAspect = 114f / 128f;
    private const float Pixel = OnboardingTrailGraphic.ReferencePixel;
    private int _index = -1;
    private int _source, _destination;
    private float _progress;
    private Look Current => character switch { Guide.Beru => beru, Guide.Ichigo => ichigo, _ => vegeta };

    public bool Supports(int count)
    {
        if (!track || !portrait || !underline || !Current.sprite || !effect || !gem || !flag || !pennant ||
            stops == null || markers == null || stops.Length != count || markers.Length != count) return false;
        for (int i = 0; i < count; ++i)
            if (!stops[i] || !markers[i]) return false;
        return true;
    }

    public void Initialise(OnboardingTourView tour)
    {
        for (int i = 0; i < stops.Length; i++)
        {
            int stop = i;
            UIButtonHover.Attach(stops[i]);
            stops[i].onClick.AddListener(() => tour.GoToStep(stop));
        }
        ApplyLook();
    }

    private void ApplyLook()
    {
        var look = Current;
        portrait.sprite = look.sprite;
        float height = guideSize * GuideAspect;
        portrait.rectTransform.sizeDelta = new Vector2(guideSize, height);
        underline.color = Color.Lerp(look.primary, Color.white, 0.12f);
        underline.rectTransform.sizeDelta = new Vector2(guideSize * .42f, 2f * Pixel);
        underline.rectTransform.anchoredPosition = Vector2.down * (height * .5f + Pixel);
        if (pennant)
        {
            var tint = character == Guide.Beru ? look.secondary : look.primary;
            pennant.color = look.flagColor.a > 0f ? look.flagColor : Color.Lerp(tint, Color.white, 0.16f);
        }
    }

    private Vector2 Point(int index) => stops[index].transform.localPosition;

    private void PositionGuide(Vector2 centre)
    {
        // The preview anchors the sprite at 51% of its height, just above the road.
        portrait.rectTransform.anchoredPosition = centre + Vector2.up * (guideSize * GuideAspect * .01f);
    }

    private void Mark(float position)
    {
        int index = Mathf.FloorToInt(position + 0.5f);
        for (int i = 0; i < markers.Length; i++)
        {
            var icon = markers[i];
            if (_index != index)
            {
                icon.enabled = i != index;
                icon.sprite = i < index ? null : i == markers.Length - 1 ? flag : gem;
                icon.color = i < index ? new Color32(101, 243, 237, 255) : Color.white;
                icon.rectTransform.sizeDelta = Vector2.one * (i < index ? 6f * Pixel : i == markers.Length - 1 ? 77.76f : 69.12f);
                icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, i < index ? 45f : 0f);
            }
            // Swap the marker while it is transparent, including on multi-stop jumps.
            float alpha = Mathf.SmoothStep(0f, 1f, (Mathf.Abs(position - i) - .48f) / .4f);
            icon.canvasRenderer.SetAlpha(alpha);
            if (i == markers.Length - 1) pennant.canvasRenderer.SetAlpha(alpha);
        }
        _index = index;
    }

    public void Select(int index)
    {
        _source = _destination = index;
        _progress = 0f;
        effect.ClearTrail();
        PositionGuide(Point(index));
        Mark(index);
    }

    public void StartTravel(int from, int to)
    {
        SetInput(false);
        Select(from);
        // Completing the tour fades the final header, with no return dash.
        if (from != stops.Length - 1 || to != 0) _destination = to;
    }

    /// <summary>Elapsed seconds since camera departure, on the same clock as the chapter roll.</summary>
    public void SampleTravel(float elapsed)
    {
        if (_source == _destination) return;
        float age = elapsed - LaunchTime;
        float progress = Mathf.SmoothStep(0f, 1f, age / travelTime);
        Vector2 from = Point(_source), to = Point(_destination);
        if (progress != _progress)
        {
            PositionGuide(OnboardingTrailGraphic.GuidePath(from, to, progress));
            Mark(Mathf.Lerp(_source, _destination, progress));
            _progress = progress;
        }
        var look = Current;
        effect.RenderTrail(from, to, progress, age, travelTime, trailFade, look.primary, look.secondary, trail);
    }

    public void SetInput(bool allowed)
    {
        foreach (var button in stops)
        {
            button.interactable = allowed;
            if (button.targetGraphic) button.targetGraphic.raycastTarget = allowed;
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        UnityEditor.EditorApplication.delayCall -= Preview;
        UnityEditor.EditorApplication.delayCall += Preview;
    }

    private void Preview()
    {
        if (!this || !portrait || !underline || !Current.sprite) return;
        ApplyLook();
    }
#endif
}

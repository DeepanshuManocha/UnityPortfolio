using System;
using TMPro;
using UnityEngine;

/// <summary>Two clipped title rows share the same timeline as the camera and guide.</summary>
[DisallowMultipleComponent]
public sealed class OnboardingChapterRoll : MonoBehaviour
{
    [Serializable]
    private class Page
    {
        public CanvasGroup title;
        public TMP_Text lead, highlight;
        public TMPTextGradient gradient;
        public CanvasGroup counter;
        public TMP_Text number;

        public void Arrange()
        {
            float x = lead.preferredWidth + 16f;
            highlight.rectTransform.anchoredPosition = Vector2.right * x;
        }

        public void Place(float offset, float opacity)
        {
            SetTop((RectTransform)title.transform, offset * 92.73f);
            SetTop((RectTransform)counter.transform, offset * 79.09f);
            title.alpha = counter.alpha = Mathf.Abs(offset) >= 1f ? 0f : opacity;
        }
    }

    [SerializeField] private Page current, next;
    [SerializeField] private RectTransform counter, eyebrow, titleWindow, route;
    [SerializeField] private CanvasGroup body, close;
    [SerializeField] private TMP_Text description;
    [SerializeField] private RectTransform instruction;

    public const float Duration = 2.24f;
    public const float FinishDuration = 2f;
    public const float BodyHiddenAt = .21f;
    private const float CompactHeight = 201.82f;
    // Open cards use the original tour's spacing on a 1920 x 1080 canvas.
    private const float BodyTop = 150.52f;
    private const float RowGap = 10f;
    private const float BottomPadding = 22f;
    private RectTransform Panel => (RectTransform)transform;
    private float _startHeight, _direction;
    private Vector2 _restingPosition;
    private bool _finishing;
    private float _targetHeight;

    public void MeasureBody()
    {
        // Measure once per bind. No layout groups or text rebuilds during the fold.
        var rect = description.rectTransform;
        float height = description.GetPreferredValues(description.text, rect.rect.width, 0f).y;
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        SetTop(instruction, height + RowGap);
        _targetHeight = BodyTop + height + BottomPadding;
        if (instruction.gameObject.activeSelf)
            _targetHeight += RowGap + instruction.rect.height;
    }

    public void Show()
    {
        current.Arrange();
        current.Place(0f, 1f);
        next.Place(1f, 0f);
        MeasureBody();
        Layout(0f, _targetHeight, 1f);
    }

    public void Begin(OnboardingTourData data, int from, int to)
    {
        _startHeight = Panel.rect.height;
        _restingPosition = Panel.anchoredPosition;
        _direction = to > from ? 1f : -1f;
        _finishing = from == data.Steps.Count - 1 && to == 0;
        if (_finishing) return;
        var step = data.Steps[to];
        UIBinding.SetText(next.lead, step.TitleLead);
        UIBinding.SetText(next.highlight, step.TitleHighlight);
        next.gradient.SetGradient(data.TitleHighlightGradient);
        UIBinding.SetText(next.number, (to + 1).ToString("00"));
        next.Arrange();
        next.Place(_direction, 0f);
    }

    public void Sample(float elapsed)
    {
        float fold = Ease(elapsed / .52f);
        float reveal = 1f - Ease(elapsed / BodyHiddenAt);
        if (!_finishing)
        {
            fold *= 1f - Ease((elapsed - 1.72f) / .52f);
            reveal += Ease((elapsed - 2.01f) / .23f);
            float roll = Ease((elapsed - .995f) / .35f);
            current.Place(-_direction * roll, 1f - .62f * roll);
            next.Place(_direction * (1f - roll), 1f - .62f * (1f - roll));
        }
        Panel.anchoredPosition = _restingPosition + Vector2.up * (16.91f * fold);
        Layout(fold, elapsed < 1.17f ? _startHeight : _targetHeight, reveal);
    }

    private void Layout(float fold, float openHeight, float reveal)
    {
        Panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Lerp(openHeight, CompactHeight, fold));
        SetTop(counter, Mathf.Lerp(28.08f, 49.31f, fold));
        SetTop(eyebrow, Mathf.Lerp(22f, 31.96f, fold));
        SetTop(titleWindow, Mathf.Lerp(46f, 79.09f, fold));
        SetTop(route, Mathf.Lerp(18.53f, 38.18f, fold));
        SetTop((RectTransform)body.transform, BodyTop + 19.09f * (1f - reveal));
        close.alpha = body.alpha = reveal;
    }

    private static float Ease(float t) => Mathf.SmoothStep(0f, 1f, t);

    private static void SetTop(RectTransform rect, float y)
    {
        rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, -y);
    }
}

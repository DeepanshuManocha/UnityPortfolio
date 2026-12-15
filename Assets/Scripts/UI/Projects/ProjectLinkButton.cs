using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>A pooled project link using the same input path as the portfolio's quick links.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Button), typeof(LayoutElement))]
public sealed class ProjectLinkButton : MonoBehaviour, IPointerDownHandler, ISubmitHandler, IDragHandler
{
    [SerializeField] private TMP_Text labelText;
    private Button _button;
    private string _url;

    private void Awake()
    {
        _button = GetComponent<Button>();
        UIButtonHover.Attach(_button);
#if !UNITY_WEBGL || UNITY_EDITOR
        _button.onClick.AddListener(Open);
#endif
    }

    public void Bind(string label, string url)
    {
        _url = url;
        labelText.text = label;
        GetComponent<LayoutElement>().preferredWidth = Mathf.Ceil(labelText.GetPreferredValues(label).x) + 100f;
    }

    private bool CanOpen => isActiveAndEnabled && _button.isActiveAndEnabled && _button.IsInteractable();

    private void Open()
    {
        if (CanOpen) WebLinkOpener.Open(_url, WebLinkMode.NewTab);
    }

    public void OnPointerDown(PointerEventData data)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        // Only the browser completes a pointer gesture. A second Unity click could bypass cancellation.
        if (CanOpen && data.button == PointerEventData.InputButton.Left)
            WebLinkOpener.ArmOnPointerDown(_url, WebLinkMode.NewTab, (RectTransform)transform, data);
#endif
    }

    public void OnSubmit(BaseEventData data)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        Open();
#endif
    }

    public void OnDrag(PointerEventData data)
    {
        data.eligibleForClick = false;
        WebLinkOpener.CancelPress();
    }

    private void OnDisable() => WebLinkOpener.CancelPress();
}

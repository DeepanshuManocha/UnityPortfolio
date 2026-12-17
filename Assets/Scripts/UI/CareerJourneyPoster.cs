using System;
using TMPro;
using UnityEngine;

/// <summary>Renders the wall independently of the optional tap-to-expand canvas.</summary>
[ExecuteAlways, DisallowMultipleComponent]
public sealed class CareerJourneyPoster : MonoBehaviour
{
    [Serializable]
    private class Card
    {
        public TMP_Text role;
        public TMP_Text dates;
        public TMP_Text description;
        public TMP_Text company;
    }

    [SerializeField] private CareerJourneyData data;
    [SerializeField] private Card[] cards = Array.Empty<Card>();

    public CareerJourneyData Data => data;

    private void OnEnable()
    {
#if UNITY_EDITOR
        Subscribe();
#endif
        Refresh();
    }

    public void Refresh()
    {
        if (data == null) return;

        for (int i = 0; i < cards.Length; ++i)
        {
            var entry = i < data.Milestones.Count ? data.Milestones[i] : null;
            var card = cards[i];
            card.role.text = entry?.Role ?? string.Empty;
            card.dates.text = entry?.Dates ?? string.Empty;
            card.description.text = entry?.Description ?? string.Empty;
            card.company.text = entry?.Company ?? string.Empty;
        }
#if UNITY_EDITOR
        Refreshed?.Invoke();
#endif
    }

#if UNITY_EDITOR
    public event Action Refreshed;
    private CareerJourneyData _subscribed;

    private void Subscribe()
    {
        if (_subscribed == data) return;
        if (_subscribed != null) _subscribed.Changed -= Refresh;
        _subscribed = data;
        if (_subscribed != null) _subscribed.Changed += Refresh;
    }

    private void OnValidate()
    {
        UnityEditor.EditorApplication.delayCall -= Rebind;
        UnityEditor.EditorApplication.delayCall += Rebind;
    }

    private void Rebind()
    {
        if (this == null || !isActiveAndEnabled) return;
        Subscribe();
        Refresh();
    }

    private void OnDisable()
    {
        UnityEditor.EditorApplication.delayCall -= Rebind;
        if (_subscribed != null) _subscribed.Changed -= Refresh;
        _subscribed = null;
    }
#endif
}

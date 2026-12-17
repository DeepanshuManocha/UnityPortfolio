using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "CareerJourney", menuName = "Portfolio/UI/Career Journey")]
public sealed class CareerJourneyData : ScriptableObject
{
    [Serializable]
    public sealed class Milestone
    {
        [Tooltip("Short name for the tab in the expanded reader.")]
        [SerializeField] private string tabLabel;
        [SerializeField, TextArea(1, 3)] private string role;
        [SerializeField] private string dates;
        [Tooltip("Line breaks are optional. Only the wall keeps them.")]
        [SerializeField, TextArea(2, 5)] private string description;
        [Tooltip("Shown in the expanded timeline. Leave blank to use the short wall description.")]
        [SerializeField, TextArea(2, 5)] private string milestoneDetail;
        [SerializeField, TextArea(1, 2)] private string company;

        public string TabLabel => tabLabel;
        public string Role => role;
        public string Dates => dates;
        public string Description => description;
        public string MilestoneDetail => string.IsNullOrWhiteSpace(milestoneDetail) ? description : milestoneDetail;
        public string Company => company;
    }

    [Tooltip("One entry per wall card, from left to right. The current poster has five cards.")]
    [SerializeField] private Milestone[] milestones = new Milestone[5];

    public IReadOnlyList<Milestone> Milestones => milestones;

#if UNITY_EDITOR
    public event Action Changed;

    private void OnValidate()
    {
        UnityEditor.EditorApplication.delayCall -= NotifyChanged;
        UnityEditor.EditorApplication.delayCall += NotifyChanged;
    }

    private void NotifyChanged()
    {
        if (this != null) Changed?.Invoke();
    }
#endif
}

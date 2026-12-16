using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public class DialogueNPC : MonoBehaviour
{
    [SerializeField] private NPCDialogueData dialogueData;
    [SerializeField] private NPCDialogueData completeQuestData;
    [FormerlySerializedAs("esNPCDeFiesta")]
    [SerializeField] private bool isPartyNpc = false;
    private bool hasGreetedToday = false;

    public string NpcId => dialogueData.NpcId;
    public string NpcName => dialogueData.NpcName;
    public VoiceType NpcVoice => dialogueData.voiceType;
    public NpcPortrait Portrait => dialogueData.portrait;
    public VoiceProfile Voice => dialogueData != null ? dialogueData.voiceProfile : null;
    private MapMarker mapMarker;

    private void Awake()
    {
        mapMarker = GetComponentInChildren<MapMarker>();
    }

    private void Start()
    {
        RefreshGoalState();
    }

    private void OnEnable()
    {
        if (!isPartyNpc)
            DayNight.OnDayPhaseChanged += OnDayPhaseChanged;

        QuestManager.OnGoalChange += HandleGoalsChanged;
        RefreshGoalState();
    }

    private void OnDisable()
    {
        if (!isPartyNpc)
            DayNight.OnDayPhaseChanged -= OnDayPhaseChanged;

        QuestManager.OnGoalChange -= HandleGoalsChanged;
    }

    private void OnDayPhaseChanged(DayPhase newPhase)
    {
        if (newPhase != DayPhase.Day && newPhase != DayPhase.FirstLight)
        {
            hasGreetedToday = false;
        }
    }

    private void HandleGoalsChanged(HashSet<string> ids)
    {
        RefreshGoalState();
    }

    public List<string> GetDialogueLines() => GetDialogue().dialogueLines;

    public DialogueContent GetDialogue()
    {
        if (dialogueData == null)
        {
            Debug.LogError("DialogueNPC on '" + name + "' has no dialogueData, so it cannot build any lines.", this);
            return DialogueContent.Empty;
        }

        if (isPartyNpc)
            return DialogueContent.Single(dialogueData.partyText, dialogueData.partyAudio);

        DayNight dayNight = DayNight.Instance;
        DayPhase currentPhaseLocal = dayNight != null ? dayNight.CurrentPhase : DayPhase.Day;
        bool isDay = currentPhaseLocal == DayPhase.Day
                || currentPhaseLocal == DayPhase.FirstLight
                || currentPhaseLocal == DayPhase.Dawn;

        if (CheckMainQuest())
            return DialogueContent.From(dialogueData.QuestDialogue, dialogueData.questAudio);

        if (CheckCompleteQuest())
            return DialogueContent.From(completeQuestData.QuestDialogue, completeQuestData.questAudio);

        if (CheckSecondaryQuest())
        {
            QuestManager.instance.AddSecondaryQuest(dialogueData.GiveSecondaryQuest);
            return DialogueContent.From(dialogueData.QuestDialogue, dialogueData.questAudio);
        }

        if (isDay)
        {
            var greeting = dialogueData.dayGreeting;
            if (greeting != null && greeting.Count != 0)
            {
                if (!hasGreetedToday)
                {
                    hasGreetedToday = true;
                    return DialogueContent.From(greeting, dialogueData.dayGreetingAudio);
                }

                int last = greeting.Count - 1;
                var clips = dialogueData.dayGreetingAudio;
                return DialogueContent.Single(greeting[last], clips != null && last < clips.Count ? clips[last] : null);
            }

            Debug.LogWarning("NPCDialogueData '" + dialogueData.name + "' has an empty dayGreeting, so a daytime " +
                            "conversation has no greeting to show; falling back to nightText.", this);
        }

        return DialogueContent.Single(dialogueData.nightText, dialogueData.nightAudio);
    }

    private void RefreshGoalState()
    {
        if (mapMarker == null) return;

        bool esGoal =
            (QuestManager.IsCurrentGoal(dialogueData.NpcId) && dialogueData.CurrentQuest != null && !dialogueData.CurrentQuest.completed)
            || (completeQuestData != null && QuestManager.IsCurrentGoal(completeQuestData.NpcId) && completeQuestData.CurrentQuest != null && !completeQuestData.CurrentQuest.completed);

        mapMarker.SetAsGoal(esGoal);
    }

    private bool CheckMainQuest()
    {
        return dialogueData.CurrentQuest != null && dialogueData.QuestDialogue.Count != 0 && QuestManager.instance.GetCurrentQuest() == dialogueData.CurrentQuest.questId;
    }

    private bool CheckCompleteQuest()
    {
        // T-057: this dereferenced completeQuestData.CurrentQuest with no guard while RefreshGoalState()
        // two methods above guards the very same expression - same file, opposite answer. An asset wired
        // as the "quest finished" follow-up without a CurrentQuest threw here on every conversation.
        if (completeQuestData == null || completeQuestData.CurrentQuest == null) return false;
        if (completeQuestData.QuestDialogue == null || completeQuestData.QuestDialogue.Count == 0) return false;

        // One lookup, into a local: an inline "if (X.instance != null) X.instance.Foo()" doubles what the
        // T-023 singleton-debt count sees for a call site that got no more coupled (T-013 learned this).
        QuestManager manager = QuestManager.instance;
        if (manager == null) return false;

        return manager.GetCurrentQuest() == completeQuestData.CurrentQuest.questId;
    }

    private bool CheckSecondaryQuest()
    {
        return dialogueData.GiveSecondaryQuest != null
               && dialogueData.GiveSecondaryQuest.questType == QuestType.Secondary
               && dialogueData.QuestDialogue.Count != 0
               && !QuestManager.instance.HasSecondaryQuest(dialogueData.GiveSecondaryQuest.questId);
    }
}
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public enum VoiceType
{
    Masculine,
    Feminine, 
    Monster
}

[CreateAssetMenu(fileName = "NewNPCDialogue", menuName = "Dialogue/NPC Dialogue Data")]

public class NPCDialogueData : ScriptableObject
{
    public string NpcName;
    [FormerlySerializedAs("tipoVoz")]
    public VoiceType voiceType = VoiceType.Masculine;
    [FormerlySerializedAs("retrato")]
    public NpcPortrait portrait;

    [Header("Voz")]
    public VoiceProfile voiceProfile;

    [Header("Doblaje: poner en el mismo orden que los textos")]
    public List<AudioClip> dayGreetingAudio;
    public AudioClip nightAudio;
    public AudioClip partyAudio;
    public List<AudioClip> questAudio;

    [Header("Dia")]
    [TextArea] public List<string> dayGreeting;   

    [Header("Noche")]
    [TextArea] public string nightText;

    [Header("Fiesta")]
    [TextArea] public string partyText;

    [Header("Quest")] 
    public string NpcId;
    [FormerlySerializedAs("ActualQuest")]
    public Quest CurrentQuest;
    [FormerlySerializedAs("ActualGoal")]
    public Goals CurrentGoal;
    public Quest GiveSecondaryQuest;
    [TextArea] public List<string> QuestDialogue;

    [ContextMenu("Create NpcId")]
    public void CreateNpcId()
    {
        NpcId = NpcName + Guid.NewGuid().ToString();
    }
    [ContextMenu("Check Dubbing")]
    [ContextMenu("Check Dubbing")]
    private void CheckDubbing()
    {
        CheckList("dayGreeting", dayGreeting, dayGreetingAudio);
        CheckList("QuestDialogue", QuestDialogue, questAudio);

        if (!string.IsNullOrEmpty(nightText) && nightAudio == null)
            Debug.LogWarning($"{name}: nightText has no dub.", this);
        if (!string.IsNullOrEmpty(partyText) && partyAudio == null)
            Debug.LogWarning($"{name}: partyText has no dub.", this);
    }

    private void CheckList(string label, List<string> texts, List<AudioClip> clips)
    {
        int textCount = texts != null ? texts.Count : 0;
        int clipCount = clips != null ? clips.Count : 0;

        if (textCount != clipCount)
            Debug.LogWarning($"{name}: {label} has {textCount} lines but {clipCount} dubs.", this);

        for (int i = 0; i < Mathf.Min(textCount, clipCount); i++)
            if (clips[i] == null)
                Debug.LogWarning($"{name}: {label}[{i}] has no dub.", this);
    }
}

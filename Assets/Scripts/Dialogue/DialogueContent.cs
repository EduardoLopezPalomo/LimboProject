using UnityEngine;
using System.Collections.Generic;

public struct DialogueContent
{
    public List<string> dialogueLines;
    public List<AudioClip> dialogueAudio;

    public static DialogueContent Empty => new DialogueContent
    { dialogueLines = new List<string>(), dialogueAudio = new List<AudioClip>() };

    public static DialogueContent Single(string line, AudioClip dialogueAudio) => new DialogueContent
    {  dialogueLines = new List<string> { line }, dialogueAudio = new List<AudioClip> { dialogueAudio } };

    public static DialogueContent From(List<string> lines, List<AudioClip> audioClips)
    {
        var result = new DialogueContent
        { dialogueLines = new List<string>(lines), dialogueAudio = new List<AudioClip>(audioClips) };
        for (int i = 0; i < result.dialogueLines.Count; i++)
            result.dialogueAudio.Add(audioClips != null && i < audioClips.Count ? audioClips[i] : null);
        return result;
    }
}

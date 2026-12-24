using UnityEngine;

public class GenericTypeWriterVoice : IDialogueVoice
{
    private readonly AudioSource source;
    private readonly SFXDefinition blip;
    private readonly int everyNChars;

    public GenericTypeWriterVoice(AudioSource source, SFXDefinition blip, int everyNChars)
    {
        this.source = source;
        this.blip = blip;
        this.everyNChars = Mathf.Max(1, everyNChars);
    }

    public float GetCharDelay(string line, float defaultDelay) => defaultDelay;
    public void StartLine(string line, AudioClip lineClip) { }
    public void OnCharTyped(char c, int index)
    {
        if (blip ==null || blip.sfx == null) return;
        if (char.IsWhiteSpace(c) || index % everyNChars != 0) return;

        source.pitch = SoundFXManager.ResolvePitch(blip.minPitch, blip.maxPitch);
        source.PlayOneShot(blip.sfx, blip.volume);
    }

    public void Stop()
    {
        source.Stop();
    }
    
}

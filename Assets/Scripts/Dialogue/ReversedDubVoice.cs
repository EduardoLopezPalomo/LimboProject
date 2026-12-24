using UnityEngine;

public class ReversedDubVoice : IDialogueVoice
{
    private readonly AudioSource source;
    private readonly IDialogueVoice fallback; // cuando no hay audio, se usa la voz normal
    private bool usingFallback;

    public ReversedDubVoice(AudioSource source, IDialogueVoice fallback)
    {
        this.source = source;
        this.fallback = fallback;
    }

    public float GetCharDelay(string line, float baseDelay) => baseDelay; // no se puede calcular el delay de cada caracter, porque no hay audio para cada caracter

    public void StartLine(string line, AudioClip lineClip)
    {
        source.Stop();
        usingFallback = lineClip == null;

        if (usingFallback)
        {
            fallback?.StartLine(line, null);
            return;
        }

        source.loop = false;
        source.pitch = 1f;
        source.volume = 1f;
        source.clip = lineClip;
        source.Play();
    }

    public void OnCharTyped(char c, int index)
    {
        if (usingFallback) fallback?.OnCharTyped(c, index);
    }

    public void Stop()
    {
        source.Stop();
        fallback?.Stop();
    }
        
    
}

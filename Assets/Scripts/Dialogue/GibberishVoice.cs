using System.Collections.Generic;
using UnityEngine;

public class GibberishVoice : IDialogueVoice
{
    private const int SampleRate = 44100;
    private static readonly Dictionary<VoiceProfile, AudioClip> blipCache = new Dictionary<VoiceProfile, AudioClip>();

    private readonly AudioSource source;
    private readonly VoiceProfile profile;
    private int charsSinceBlip;

    public GibberishVoice(AudioSource source, VoiceProfile profile)
    {
        this.source = source;
        this.profile = profile;
    }

    public float GetCharDelay(string line, float defaultDelay) =>
        profile != null && profile.charDelay > 0f ? profile.charDelay : defaultDelay;

    public void StartLine(string line, AudioClip lineClip) => charsSinceBlip = 0;

    public void OnCharTyped(char c, int index)
    {
        if (profile == null || !char.IsLetterOrDigit(c))
        {
            charsSinceBlip = 0;
            return;
        }

        if (++charsSinceBlip < profile.charsPerSyllable) return;
        charsSinceBlip = 0;

        // Deterministic: the same letter always gives the same note for this voice,
        // so a line sounds identical every time it is read.
        int step = char.ToLowerInvariant(c) % (profile.pitchRangeSemitones + 1);
        source.pitch = profile.basePitch * Mathf.Pow(2f, step / 12f);
        source.PlayOneShot(GetBlip(profile), profile.volume);
    }

    public void Stop() => source.Stop();

    private static AudioClip GetBlip(VoiceProfile p)
    {
        if (blipCache.TryGetValue(p, out AudioClip cached) && cached != null) return cached;

        int count = Mathf.CeilToInt(p.syllableDuration * SampleRate);
        float[] data = new float[count];
        float phase = 0f;
        float step = p.baseFrequency / SampleRate;

        for (int i = 0; i < count; i++)
        {
            float t = (float)i / count;
            float envelope = Mathf.Min(t / 0.1f, 1f) * (1f - t); // fast attack, linear decay
            data[i] = Sample(p.wave, phase) * envelope * 0.5f;
            phase = (phase + step) % 1f;
        }

        AudioClip clip = AudioClip.Create("gibberish_" + p.name, count, 1, SampleRate, false);
        clip.SetData(data, 0);
        blipCache[p] = clip;
        return clip;
    }

    private static float Sample(VoiceProfile.Wave wave, float phase)
    {
        switch (wave)
        {
            case VoiceProfile.Wave.Sine:     return Mathf.Sin(phase * Mathf.PI * 2f);
            case VoiceProfile.Wave.Triangle: return 1f - 4f * Mathf.Abs(phase - 0.5f);
            case VoiceProfile.Wave.Saw:      return 2f * phase - 1f;
            default:                         return phase < 0.5f ? 1f : -1f;
        }
    }
}

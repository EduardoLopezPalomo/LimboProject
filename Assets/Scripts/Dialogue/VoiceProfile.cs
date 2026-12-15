using UnityEngine;

[CreateAssetMenu(fileName = "NewVoiceProfile", menuName = "Dialogue/Voice Profile")]
public class VoiceProfile : ScriptableObject
{
    public enum Wave {Sine, Triangle, Square, Saw}
    [Header("Timbre")]
    public Wave wave = Wave.Square;
    public float baseFrequency = 220f;
    [Range(0.3f, 3f)] public float basePitch = 1f;
    [Range(0, 12)] public int pitchRangeSemitones = 5;
    [Range(0.02f, 0.2f)] public float syllableDuration = 0.07f;
    [Range(0f, 1f)] public float volume = 0.6f;

    [Header("Speed")]
    [Min(1)] public int charsPerSyllable = 2;
    [Tooltip("0 = use the DialogueUI default typewriter delay")]
    public float charDelay = 0f;

}

using UnityEngine;

// este script es solo para tener un tipo de dato que represente la voz de un npc, no tiene funcionalidad por si mismo
// osea es la interfaz que implementan los diferentes tipos de voces de npc, como la voz normal, la voz invertida, la voz en gibberish, etc

public interface IDialogueVoice
{
    /// <summary>Seconds between characters for this line.</summary>
    float GetCharDelay(string line, float defaultDelay);

    /// <summary>A new line is about to start typing. lineClip is the dub for that line (can be null).</summary>
    void StartLine(string line, AudioClip lineClip);

    /// <summary>One more character just appeared on screen.</summary>
    void OnCharTyped(char c, int index);

    /// <summary>Stop whatever is sounding.</summary>
    void Stop();
}

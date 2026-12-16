using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Serialization;

[Serializable]
public struct DialogueInitData
{
    public List<string> lines;
    public string npcId;
    public string characterName;
    public VoiceType voice;
    public NpcPortrait portrait;
    public PlayerInput input;
    public VoiceProfile voiceProfile;
    public List<AudioClip> audioClips;
}

public class DialogueUI : MonoBehaviour
{
    public static event System.Action<string> OnEndDialogue;
    
    [FormerlySerializedAs("panelDialogo")]
    [SerializeField] private GameObject dialoguePanel;
    [FormerlySerializedAs("textoDialogo")]
    [SerializeField] private TMP_Text dialogueText;
    [FormerlySerializedAs("nombreNPC")]
    [SerializeField] private TMP_Text npcNameText;
    [SerializeField] private NPCBlinkAnimation avatar;

    [Header("Efecto de escritura")]
    [FormerlySerializedAs("velocidadEscritura")]
    [SerializeField] private float typewriterDelay = 0.03f;
    [FormerlySerializedAs("sfxHablaMasculina")]
    [SerializeField] private List<SFXDefinition> masculineTalkSfx;
    [FormerlySerializedAs("sfxHablaFemenina")]
    [SerializeField] private List<SFXDefinition> feminineTalkSfx;
    [FormerlySerializedAs("sfxHablaMonstruo")]
    [SerializeField] private List<SFXDefinition> monsterTalkSfx;

    [Header("Voz")]
    [SerializeField] private AudioSource voiceSource;
    [SerializeField] private SFXDefinition genericBlip;
    private List<AudioClip> clipQueue = new List<AudioClip>();
    private AudioClip currentClip;

    private VoiceProfile currentProfile;

    private DialogueSFXMode mode = DialogueSFXMode.Generic;
    private IDialogueVoice genericVoice;
    private IDialogueVoice activeVoice;

    private string currentNpcId;
    private VoiceType currentVoice;
    private Queue<string> lineQueue = new Queue<string>();
    private PlayerInput currentPlayerInput;
    private Coroutine typewriterCoroutine;
    private bool isTyping = false;
    private string currentLine = "";

    private bool InDialogue = false;

    // T-075: the cursor authority is resolved once per component lifetime, the MapToggle pattern.
    private bool cursorAuthorityLookupDone;

    /// <summary>T-046 B4: "Interact" used to be looked up by name every frame of every dialogue.</summary>
    private readonly CachedInputAction interactActionCache = new CachedInputAction("Interact");

    private void OnEnable()
    {
        IConversation.OnDialogueInit += DialogueInit;
        RegisterWithCursorAuthority();
        EnsureClickAdvance();
        SoundMixerManager.OnDialogueSFXModeChanged += HandleSFXModeChanged;
        SoundMixerManager mixer = SoundMixerManager.instance;
        if (mixer != null) mode = mixer.GetDialogueSFXMode();
    }

    private void OnDisable()
    {
        IConversation.OnDialogueInit -= DialogueInit;
        SoundMixerManager.OnDialogueSFXModeChanged -= HandleSFXModeChanged;
    }

    private void Update()
    {
        bool talking = isTyping;
        if (mode == DialogueSFXMode.Reversed && currentClip != null)
            talking = voiceSource.isPlaying;
        avatar.SetTalking(talking);
        if (!InDialogue || currentPlayerInput == null) return;

        InputAction interactAction = interactActionCache.Get(currentPlayerInput);
        if (interactAction != null && interactAction.WasPressedThisFrame()) AdvanceDialogue();
    }

    /// <summary>
    /// T-075: the one "advance the dialogue" seam. The Interact action lands here from Update; a
    /// mouse click would land here too, so the two can never drift apart. Same behaviour the inline
    /// if/else always had: a typing line completes instantly, the next press moves on.
    /// </summary>
    public void AdvanceDialogue()
    {
        if (!InDialogue) return;

        if (isTyping) CompleteLineInstantly();
        else ShowNextLine();
    }

    private void HandleSFXModeChanged(DialogueSFXMode newMode)
    {
        mode = newMode;
    }

    /// <summary>
    /// T-075: hand the dialogue panel to the cursor authority so the hardware mouse appears while a
    /// dialogue is up. Resolved once (the MapToggle lookup pattern); a scene without a player - no
    /// authority - keeps today's behaviour and is named once, not per dialogue.
    /// CLICK-TO-ADVANCE IS DEFERRED on purpose: the panel is a nested prefab instance (stripped YAML,
    /// source guid 63b42ffd...) whose graphic/raycast topology is unverified, and a handler on the
    /// wrong GO is a silently dead click - worse than an honest follow-up inside T-075.
    /// </summary>
    private void RegisterWithCursorAuthority()
    {
        if (dialoguePanel == null) return;
        if (cursorAuthorityLookupDone) return;
        cursorAuthorityLookupDone = true;

        UiCursorController authority = FindFirstObjectByType<UiCursorController>();
        if (authority == null)
        {
            Debug.LogWarning($"{name} found no UiCursorController in the scene, so the hardware cursor stays locked during dialogue and cannot click anything (T-075). Dialogue itself is unaffected.", this);
            return;
        }

        authority.RegisterPanel(UiCursorController.CursorOwner.Dialogue, dialoguePanel);
    }

    /// <summary>
    /// T-075: puts the click-to-advance handler on the dialogue panel's root. Measured 12/09: the
    /// root ("Dialogue") carries a Transform and nothing else, while all nine of its graphics
    /// (DialogueBox, the face parts, NpcText, NpcName) are raycast targets - and uGUI walks UP from
    /// the hit GameObject, so one handler on the root receives a click on ANY part of the dialogue.
    /// Runtime AddComponent (idempotent): no prefab surgery on a nested instance, and it survives
    /// the panel's SetActive toggling between dialogues. The isPlaying guard matters: OnEnable runs
    /// for scene objects in the editor too, and AddComponent there would dirty the scene asset.
    /// </summary>
    private void EnsureClickAdvance()
    {
        if (!Application.isPlaying) return;
        if (dialoguePanel == null) return;

        if (dialoguePanel.GetComponent<DialogueClickAdvance>() == null)
        {
            DialogueClickAdvance handler = dialoguePanel.AddComponent<DialogueClickAdvance>();
            handler.owner = this;
        }
    }

    private void DialogueInit(DialogueInitData data)
    {
        InDialogue = true;
        currentProfile = data.voiceProfile;
        clipQueue = data.audioClips != null ? new List<AudioClip>(data.audioClips) : new List<AudioClip>();
        ShowDialogue(data.lines, data.npcId, data.characterName, data.voice, data.portrait, data.input);
    }


    private void ShowDialogue(List<string> lines , string npcId, string characterName, VoiceType voice, NpcPortrait portrait, PlayerInput input = null)
    {

        lineQueue = new Queue<string>(lines);
        currentPlayerInput = input;
        npcNameText.text = characterName;
        currentVoice = voice;
        currentNpcId = npcId;
        //if (retratoNPC != null)
          //  retratoNPC.sprite = retrato;
        avatar.SetPortrait(portrait);

        dialoguePanel.SetActive(true);
        ShowNextLine();
    }

    public void ShowNextLine()
    {
        if (lineQueue.Count == 0)
        {
            CloseDialogue();
            return;
        }

        currentLine = lineQueue.Dequeue();
        currentClip = clipQueue.Count > 0 ? clipQueue[0] : null;
        if (clipQueue.Count > 0) clipQueue.RemoveAt(0);

        if (typewriterCoroutine != null)
            StopCoroutine(typewriterCoroutine);

        typewriterCoroutine = StartCoroutine(TypeText(currentLine));
    }

    private IEnumerator TypeText(string line)
    {
        isTyping = true;
        dialogueText.text = "";

        activeVoice = ResolveVoice();
        activeVoice?.Stop();
        activeVoice?.StartLine(line, currentClip);
        float delay = activeVoice != null ? activeVoice.GetCharDelay(line, typewriterDelay) : typewriterDelay;

        for (int i = 0; i < line.Length; i++)
        {
            dialogueText.text += line[i];
            activeVoice?.OnCharTyped(line[i], i);
            yield return new WaitForSeconds(delay);
        }

        isTyping = false;
    }

    private IDialogueVoice ResolveVoice()
    {
        genericVoice ??= new GenericTypeWriterVoice(voiceSource, genericBlip, 2);

        switch (mode)
        {
            case DialogueSFXMode.Gibberish:
                return currentProfile != null ? new GibberishVoice(voiceSource, currentProfile) : genericVoice;
            case DialogueSFXMode.Off:
                return null;
            case DialogueSFXMode.Reversed:
                return new ReversedDubVoice(voiceSource, genericVoice);
            default:
                return genericVoice;
        }
    }

    private SFXDefinition GetClipForVoice()
    {
        List<SFXDefinition> voiceClips = currentVoice switch
        {
            VoiceType.Masculine => masculineTalkSfx,
            VoiceType.Feminine => feminineTalkSfx,
            VoiceType.Monster => monsterTalkSfx,
            _ => masculineTalkSfx
        };

        if (voiceClips == null || voiceClips.Count == 0) return null;

        return voiceClips[UnityEngine.Random.Range(0, voiceClips.Count)];
    }

    private void CompleteLineInstantly()
    {
        if (typewriterCoroutine != null)
            StopCoroutine(typewriterCoroutine);
        
        activeVoice?.Stop();
        dialogueText.text = currentLine;
        isTyping = false;
    }

    private void CloseDialogue()
    {
        dialoguePanel.SetActive(false);
        currentClip = null;
        activeVoice?.Stop();
        InDialogue = false;
        if (currentPlayerInput != null)
            currentPlayerInput.SwitchCurrentActionMap("Player");
        OnEndDialogue?.Invoke(currentNpcId);
    }

    /// <summary>
    /// T-075: click-to-advance. Lives on the dialogue panel's root (added by EnsureClickAdvance) and
    /// forwards to the same AdvanceDialogue seam the Interact action uses, so mouse and keyboard can
    /// never drift apart. Any button advances - a dialogue click is forgiving by nature.
    /// </summary>
    private class DialogueClickAdvance : MonoBehaviour, IPointerClickHandler
    {
        public DialogueUI owner;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (owner != null) owner.AdvanceDialogue();
        }
    }
}
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class PauseMenu : MonoBehaviour
{
    public GameObject OptionMenu;
    public GameObject HUD;
    public Button continueButton;
    public string levelToLoad = "Main Menu";
    public float DurationMusicFade = 2f;

    [HideInInspector] public GameObject player { set; private get; }

    private Canvas canvas;
    private ChangeActionMap changeActionMap;

    private void Awake()
    {
        canvas = GetComponent<Canvas>();
        changeActionMap = GetComponent<ChangeActionMap>();
    }

    private void OnEnable()
    {
        continueButton.Select();
    }

    public void Continue()
    {
        gameObject.SetActive(false);
        HUD.SetActive(true);
        changeActionMap.ChangeToPlayer();
        // D-18: pops the pause menu's own owner. With the big map open underneath (the bug the
        // user reported 2026-12-10), the map still holds the clock: the world stays frozen, and
        // MapToggle re-hides the HUD this line just re-showed (PlayerHUDMenu.OnEnable -> Init).
        TimeEffectsManager.ResumeGame(TimeEffectsManager.PauseOwner.PauseMenu);
        SoundMixerManager.instance.FadeVolumeToTarget(MixerNames.pausedVolume, 0f, DurationMusicFade);

    }

    public void Options()
    {
        OptionMenu.SetActive(true);
        gameObject.SetActive(false);
    }

    public void Save()
    {
        SaveSystem.SaveGame(player);
    }

    public void MainMenu()
    {
        TimeEffectsManager.ResumeGame(TimeEffectsManager.PauseOwner.PauseMenu);
        VFXManager.Instance.CancelAll();
        SoundMixerManager.instance.FadeVolumeToTarget(MixerNames.pausedVolume, 0f, DurationMusicFade);
        LevelLoader.Instance.LoadLevelAsync(levelToLoad);
        canvas.sortingOrder = -1;
        DayNight.Instance.CanChangePhase = false;
    }
}

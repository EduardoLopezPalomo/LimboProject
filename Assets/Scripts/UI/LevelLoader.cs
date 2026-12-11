using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;


public class LevelLoader : MonoBehaviour
{
    public Animator animator;
    public float transitionTime = 1f;
    public float MusicFadeTime = 2f;

    public static LevelLoader Instance;

    // Scene names that already-written save files can still carry, mapped to the name that
    // scene has today. WorldData.sceneName stores SceneManager.GetActiveScene().name, which
    // is the scene FILE name, so renaming a scene silently breaks every save taken in it
    // (GameLoader replays that string straight into SceneManager.LoadSceneAsync).
    // Key = name stored by an older save, value = the current scene name.
    // T-038 (2026-11-10) renamed Assets/Scenes/Pueblo.unity to Assets/Scenes/Village.unity.
    private static readonly Dictionary<string, string> legacySceneNames = new Dictionary<string, string>
    {
        { "Pueblo", "Village" },
    };

    /// <summary>True while the loading veil still covers the screen (a child CanvasGroup is above
    /// ~0 alpha). MapToggle refuses to open the big map under it: pausing the world freezes this
    /// Animator (only EyeAnimation carries the play-while-paused mechanism), so an M pressed mid-
    /// fade used to strand the veil at ~90% opacity over the map for as long as the map stayed up
    /// (measured 2026-12-09: alpha frozen at 0.90 while the map was open).</summary>
    public bool IsVeilUp
    {
        get
        {
            for (int i = 0; i < transform.childCount; i++)
            {
                UnityEngine.CanvasGroup cg = transform.GetChild(i).GetComponent<UnityEngine.CanvasGroup>();
                if (cg != null && cg.alpha > 0.05f) return true;
            }
            return false;
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    public void LoadLevelAndTeleportAsync(string name, Vector3 point, Quaternion rotation, bool useAttributeCache)
    {
        string sceneName = ResolveSceneName(name);
        if (sceneName == null) return;

        // D-18's static-state rule: new scene -> empty owner set. A paused owner destroyed
        // mid-load (its pop never runs) would keep the NEXT scene frozen forever, so every load
        // clears the set and releases the clock with it - here, after the name resolves, so a
        // refused load leaves the owners alone.
        TimeEffectsManager.ClearPauseOwners();

        StartCoroutine(LoadLevelAndTeleportAsyncCoroutine(sceneName, point, rotation, useAttributeCache));
    }


    public void LoadLevelAsync(string name, System.Action onLoaded = null, bool useAttributeCache = true)
    {
        string sceneName = ResolveSceneName(name);
        if (sceneName == null) return;

        // D-18's static-state rule: new scene -> empty owner set. A paused owner destroyed
        // mid-load (its pop never runs) would keep the NEXT scene frozen forever, so every load
        // clears the set and releases the clock with it - here, after the name resolves, so a
        // refused load leaves the owners alone.
        TimeEffectsManager.ClearPauseOwners();

        StartCoroutine(LoadLevelAsyncCoroutine(sceneName, onLoaded, useAttributeCache));
    }

    // Resolves a requested scene name against the scenes that are actually in the build and
    // migrates names that a scene rename left behind in saves or in serialized data.
    // Returns null and logs the reason when nothing can be loaded: SceneManager.LoadSceneAsync
    // answers an unknown name with null + a log line, which used to turn into a
    // NullReferenceException inside the coroutine with the screen already faded to black.
    private static string ResolveSceneName(string requestedName)
    {
        if (string.IsNullOrEmpty(requestedName))
        {
            Debug.LogError("LevelLoader was asked to load an empty scene name, nothing to do.");
            return null;
        }

        if (IsSceneInBuild(requestedName)) return requestedName;

        string renamedTo;
        if (legacySceneNames.TryGetValue(requestedName, out renamedTo) && IsSceneInBuild(renamedTo))
        {
            Debug.LogWarning($"Scene '{requestedName}' was renamed to '{renamedTo}', loading the renamed scene instead.");
            return renamedTo;
        }

        Debug.LogError($"Scene '{requestedName}' cannot be loaded: it is not in Build Settings. Build scenes: {BuildSceneNames()}.");
        return null;
    }

    public static bool IsSceneInBuild(string sceneName)
    {
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            if (GetBuildSceneName(i) == sceneName) return true;
        }

        return false;
    }

    private static string BuildSceneNames()
    {
        List<string> names = new List<string>();
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            names.Add(GetBuildSceneName(i));
        }

        return string.Join(", ", names);
    }

    private static string GetBuildSceneName(int buildIndex)
    {
        return Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(buildIndex));
    }

    private PlayerInput GetPlayerInput()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        return player != null ? player.GetComponent<PlayerInput>() : null;
    }

    private void SavePlayerGASState()
    {
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        player?.GetComponent<PlayerGASPersistence>()?.SaveState();
    }

    private void RestorePlayerGASState()
    {
        GameObject newPlayer = GameObject.FindGameObjectWithTag("Player");
        newPlayer?.GetComponent<PlayerGASPersistence>()?.RestoreState();
    }

    private void TeleportPlayer(Vector3 point, Quaternion rotation)
    {
        GameObject newPlayer = GameObject.FindGameObjectWithTag("Player");

        CharacterController cc = newPlayer.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        newPlayer.transform.SetPositionAndRotation(point, rotation);

        if (cc != null) cc.enabled = true;
    }

    IEnumerator LoadLevelAsyncCoroutine(string levelName, System.Action onLoaded, bool useAttributeCache)
    {
        // The player is re-instantiated with the new scene and its PlayerInput re-pairs from
        // scratch, so remember the scheme the old player was on and re-apply it after the load
        // (T-080: a gamepad player came back showing keyboard icons until the first button
        // press auto-switched the scheme back). Captured before DeactivateInput - deactivation
        // keeps the scheme, but capturing first keeps the intent obvious.
        string controlSchemeBeforeLoad = GetPlayerInput()?.currentControlScheme;

        animator.SetTrigger("StartLoading");
        GetPlayerInput()?.DeactivateInput();
        if (useAttributeCache) SavePlayerGASState();
        float MaxVolume = SoundMixerManager.instance.GetMasterVolume();
        SoundMixerManager.instance.ParallelFadeVolume(MixerNames.masterVolume, -80f, MusicFadeTime);

        yield return new WaitForSecondsRealtime(transitionTime);

        AsyncOperation asyncLoad = SceneManager.LoadSceneAsync(levelName);

        while (!asyncLoad.isDone)
        {
            yield return null;
        }
        SoundMixerManager.instance.ParallelFadeVolume(MixerNames.masterVolume, MaxVolume, MusicFadeTime);
        animator.SetTrigger("EndLoading");
        if (useAttributeCache) RestorePlayerGASState();
        onLoaded?.Invoke();
        GetPlayerInput()?.ActivateInput();
        RestoreControlScheme(GetPlayerInput(), controlSchemeBeforeLoad);

        if ("FirstForest" == levelName)
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
                SaveSystem.SaveGame(player, false);
        }
    }

    IEnumerator LoadLevelAndTeleportAsyncCoroutine(string levelName, Vector3 point, Quaternion rotation, bool useAttributeCache)
    {
        // See LoadLevelAsyncCoroutine: the scheme the old player was on is remembered across
        // the load and re-applied once input is live again (T-080).
        string controlSchemeBeforeLoad = GetPlayerInput()?.currentControlScheme;

        animator.SetTrigger("StartLoading");
        GetPlayerInput()?.DeactivateInput();
        if (useAttributeCache) SavePlayerGASState();
        float MaxVolume = SoundMixerManager.instance.GetMasterVolume();
        SoundMixerManager.instance.ParallelFadeVolume(MixerNames.masterVolume, -80f, MusicFadeTime);

        yield return new WaitForSecondsRealtime(transitionTime);

        AsyncOperation asyncLoad = SceneManager.LoadSceneAsync(levelName);

        while (!asyncLoad.isDone)
        {
            yield return null;
        }
        TeleportPlayer(point, rotation);
        SoundMixerManager.instance.ParallelFadeVolume(MixerNames.masterVolume, MaxVolume, MusicFadeTime);
        animator.SetTrigger("EndLoading");
        if (useAttributeCache) RestorePlayerGASState();
        GetPlayerInput()?.ActivateInput();
        RestoreControlScheme(GetPlayerInput(), controlSchemeBeforeLoad);
    }

    // Re-applies the control scheme the player was on before a scene load (T-080).
    //
    // Why this exists: the Player prefab leaves defaultControlScheme empty, so every fresh
    // PlayerInput picks its scheme in AssignUserAndDevices -> FindControlSchemeForDevices,
    // which scores KeyboardMouse (two mandatory requirements: keyboard + mouse) above Gamepad
    // (three optional requirements). With a keyboard plugged in - always - a gamepad player
    // came back from a scene change on KeyboardMouse: keyboard icons in the HUD, and gamepad
    // bindings inactive until the first button press tripped the auto-switch.
    //
    // The switch is only made when at least one connected device supports the remembered
    // scheme: SwitchCurrentControlScheme with no matching device would unpair the keyboard
    // and mouse and activate the scheme device-less, stranding input until the next key
    // press re-pairs. With nothing supporting it (gamepad unplugged mid-load, or the name
    // gone from the asset), the fresh pairing is kept and the reason is logged.
    private static void RestoreControlScheme(PlayerInput playerInput, string scheme)
    {
        if (playerInput == null || string.IsNullOrEmpty(scheme)) return;
        if (scheme == playerInput.currentControlScheme) return; // the fresh pairing already agrees

        InputControlScheme? remembered = null;
        if (playerInput.actions != null)
            remembered = playerInput.actions.FindControlScheme(scheme);
        if (remembered == null)
        {
            Debug.LogWarning($"LevelLoader: control scheme '{scheme}' remembered across the scene load is not in the player's action asset - keeping '{playerInput.currentControlScheme}'.");
            return;
        }

        var supportingDevices = new List<InputDevice>();
        foreach (InputDevice device in InputSystem.devices)
        {
            if (remembered.Value.SupportsDevice(device))
                supportingDevices.Add(device);
        }

        if (supportingDevices.Count == 0)
        {
            Debug.LogWarning($"LevelLoader: no connected device supports the control scheme '{scheme}' remembered across the scene load - keeping '{playerInput.currentControlScheme}'.");
            return;
        }

        playerInput.SwitchCurrentControlScheme(scheme, supportingDevices.ToArray());
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public static class TimeEffectsManager
{
    /// <summary>
    /// D-18 option 1 (answered 2026-11-17; implemented 2026-12-10 for the bug the user hit testing
    /// the map: big map open -> Escape -> Continue handed the clock back while the map still owned
    /// the screen, and the HUD came back with it). The world clock is reference-counted over NAMED
    /// owners instead of one boolean: a screen pushes its owner on PauseGame and pops it on
    /// ResumeGame, timeScale goes to 0 on the first push, and the clock is released only when the
    /// set empties. Both directions are idempotent per owner, so one screen's close can no longer
    /// release a clock another screen still holds.
    /// </summary>
    public enum PauseOwner
    {
        /// <summary>The big map (MapToggle): owns the screen while it is up.</summary>
        Map,
        /// <summary>The pause menu: pushed by PlayerUIController.PressStartButton, popped by
        /// PauseMenu.Continue / MainMenu and by PlayerUIController.RestoreFrom.</summary>
        PauseMenu,
        /// <summary>The ability menu: pushed by PlayerUIController.PressAbilityMenuButton, popped
        /// by PlayerUIController.RestoreFrom.</summary>
        AbilityMenu,
        /// <summary>The death menu: pushed by DeathMenu.OnEnable, popped by its ReStartGame and
        /// MainMenu.</summary>
        DeathMenu,
        /// <summary>The teleport confirmation popup: pushed by TeleportScript on the trigger,
        /// popped by PopUpUI.Confirm / Cancel.</summary>
        TeleportPopup,
        /// <summary>A tutorial modal (TutorialTrigger): pushed when a tutorial zone opens its
        /// frozen confirm-to-read panels, popped when the player confirms the last step
        /// (Enter / the panel's confirm button). T-077, design request 2026-12-10.</summary>
        Tutorial
    }

    private static readonly HashSet<PauseOwner> pauseOwners = new HashSet<PauseOwner>();
    private static CoroutineRunner runner;
    private static float defaultTimeScale = 1f;

    /// <summary>
    /// True while at least one owner holds the clock. T-058 M4's MapToggle.CanOpenMap reads it to
    /// refuse opening the map over another paused screen - and since D-18 the map's own push keeps
    /// it true until the map closes, so "already paused" and "someone owns the world" are still the
    /// same fact; only the release side is per owner now.
    /// </summary>
    public static bool IsPaused => pauseOwners.Count > 0;

    /// <summary>Pushes an owner. The clock stops on the FIRST push only; pushing while someone
    /// already holds the clock changes nothing but the set - the old boolean's no-op, kept.</summary>
    public static void PauseGame(PauseOwner owner)
    {
        if (pauseOwners.Count == 0)
        {
            EnsureRunner();
            runner.CancelActiveSlowMo();

            Time.timeScale = 0f;
        }

        pauseOwners.Add(owner);
    }

    /// <summary>Pops an owner; the clock is released only when the set empties. A pop without a
    /// matching push is a no-op that deliberately does NOT touch timeScale - the resume-without-
    /// pause sites D-18 flagged (PauseMenu, PopUpUI) must not be able to stomp a running
    /// slow-motion, and the old boolean let a stray resume clear whoever's pause it was.</summary>
    public static void ResumeGame(PauseOwner owner)
    {
        if (!pauseOwners.Remove(owner)) return;

        if (pauseOwners.Count == 0)
        {
            Time.timeScale = defaultTimeScale;
        }
    }

    /// <summary>
    /// D-18's static-state rule: new scene -> empty owner set. Static state survives a level load,
    /// and an owner destroyed mid-load without its pop (the unload order beating a scene object's
    /// ResumeGame) would keep the NEXT scene frozen forever. LevelLoader calls this once the
    /// requested scene name resolves - a refused load leaves the owners alone - and the clock is
    /// released with the set, because a fresh scene is unpaused by definition.
    /// </summary>
    public static void ClearPauseOwners()
    {
        pauseOwners.Clear();
        Time.timeScale = defaultTimeScale;
    }


    
    public static void DoParrySlowMotion(float scale, float duration, float recoverDuration)
    {
        if (IsPaused) return; 

        EnsureRunner();
        runner.StartSlowMo(scale, duration, recoverDuration);
    }
    
    private static void EnsureRunner()
    {
        if (runner != null) return;

        var go = new GameObject("TimeEffectsRunner");
        Object.DontDestroyOnLoad(go);
        runner = go.AddComponent<CoroutineRunner>();
    }
    
    private class CoroutineRunner : MonoBehaviour
    {
        private Coroutine activeSlowMo;

        public void StartSlowMo(float scale, float duration, float recoverDuration)
        {
            if (activeSlowMo != null)
            {
                StopCoroutine(activeSlowMo);
            }
            activeSlowMo = StartCoroutine(SlowMoRoutine(scale, duration, recoverDuration));
        }
        
        public void CancelActiveSlowMo()
        {
            if (activeSlowMo != null)
            {
                StopCoroutine(activeSlowMo);
                activeSlowMo = null;
            }
        }
        
        private IEnumerator SlowMoRoutine(float scale, float duration, float recoverDuration)
        {
            Time.timeScale = scale;

            yield return new WaitForSecondsRealtime(duration);

            float elapsed = 0f;
            float startScale = Time.timeScale;
            while (elapsed < recoverDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                Time.timeScale = Mathf.Lerp(startScale, 1f, elapsed / recoverDuration);
                yield return null;
            }

            Time.timeScale = 1f;
            activeSlowMo = null;
        }
    }
}

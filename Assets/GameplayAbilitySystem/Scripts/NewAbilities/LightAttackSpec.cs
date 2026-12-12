using StarterAssets;
using System.Collections;
using Unity.VisualScripting;
using UnityEngine;

public class LightAttackSpec : GameplayAbilitySpec
{
    public override bool AllowReactivationWhileActive => true;
    
    private Animator animator;
    private ThirdPersonController controller;
    private CharacterController characterController;
    private PlayerWeaponController weaponController;
    private StarterAssetsInputs starterInputs;
    private CharacterSFX characterSFX;
    private AbilityHolder abilityHolder;

    private int comboIndex;
    private bool inCombo;
    private bool canReceiveInput;
    private bool bufferedInput;
    private Vector3 attackDirection;
    private Transform attackTarget;
    private bool attackAssistActive;
    private Coroutine attackAssistCoroutine;
    private Vector3 attackDestination;
    private float comboEndTime;
    private float comboCooldown = 0.3f;

    // ---- pass 2 (2026-12-12): "one click, one VISIBLE swing" ----
    // Play-test verdict on pass 1: the hit gating was right, but an unpressed swing still showed
    // its whole motion, because the cut sat on the NEXT swing's EnableSwordCollider - by then its
    // wind-up had been playing for a while. The cut now sits on the current swing's
    // DisableSwordCollider (hitbox end, before the next wind-up is worth showing), and the clip
    // position is remembered: a click inside the resume window jumps straight back to it instead
    // of restarting from swing 1.
    /// <summary>The swing this activation's click armed: 0 for a fresh combo, N when the clip
    /// jumped back to swing N+1. It lands without a press of its own; every later swing in the
    /// same continuous playback consumes one buffered press.</summary>
    private int armedSwing;
    /// <summary>Swings baked into PlayerAttack.anim. Keep in sync with the clip's
    /// EnableSwordCollider events and PlayerWeaponDamage.gameplayEffects (handbook 4-slot limit):
    /// after the last one a cut completes the combo instead of resuming into nothing.</summary>
    private int totalSwings = 4;
    private bool resumePending;
    private float resumeNorm;
    private int resumeComboIndex;
    private float resumeWindowEnd;
    /// <summary>Where the CURRENT playback entered: the norm and the time. The cut computes the
    /// clip position from these (see DisableSwordCollider) because a StateInfo read after a
    /// Animator.Play entry returns the entry value, not the playhead - measured 12/12/2026.</summary>
    private float playbackEntryTime;
    private float playbackEntryNorm;
    /// <summary>How long an interrupted combo stays pickable-up, real seconds. Feel knob - same
    /// pattern as comboCooldown (field initializer; T-017 will move these onto the asset).</summary>
    private float resumeWindow = 0.75f;
    /// <summary>Decisions are ignored for this long after a playback ENTERS (fresh or resumed).
    /// A resume lands at the saved position, which can sit right on an event boundary - measured
    /// 12/12/2026: a resume landing next to DisableSwordCollider was re-cut in the same breath,
    /// saving the same position again ("fragment of the last swing, nothing after"). The grace
    /// lets the first post-resume events play out; it never reaches a real decision (D1 is 0.56 s
    /// after a fresh entry, and every Disable is >= 0.267 s of clip after its Enable).</summary>
    private float entryGrace = 0.15f;
    private const string AttackLayerName = "AttackLayer";
    private const string AttackStateName = "Attack";
    private const string ComboClipName = "PlayerAttack";
    private int attackLayerIndex = -1;
    private int attackStateHash;
    private bool warnedNoAttackLayer;

    private float forwardDistanceRay;
    private float lateralDistanceRay;
    private float attackAssistSpeed;
    private float dashStopDistance;
    private float dashDefaultDistance;
    private float rotationSpeed;
    private LayerMask enemyLayer;

    public LightAttackSpec(GameplayAbility ability, GameObject owner, float ForwardDistanceRay, float LateralDistanceRay, float AttackAssistSpeed, float DashStopDistance, float DashDefaultDistance, float RotationSpeed)
        : base(ability, owner)
    {
        animator = owner.GetComponent<Animator>();
        controller = owner.GetComponent<ThirdPersonController>();
        abilityHolder = owner.GetComponent<AbilityHolder>();
        weaponController = owner.GetComponent<PlayerWeaponController>();
        characterController = owner.GetComponent<CharacterController>();
        starterInputs = owner.GetComponent<StarterAssetsInputs>();
        characterSFX = owner.GetComponent<CharacterSFX>();
        enemyLayer = Layers.MaskOf(Layers.EnemyLayer);

        lateralDistanceRay = LateralDistanceRay;
        forwardDistanceRay = ForwardDistanceRay;
        attackAssistSpeed = AttackAssistSpeed;
        dashStopDistance = DashStopDistance;
        dashDefaultDistance = DashDefaultDistance;
        rotationSpeed = RotationSpeed;
    }
    
    public override bool CanActivateAbility()
    {
        if (abilityHolder.IsAbilityActive(AbilityIds.Dash) || abilityHolder.IsAbilityActive(AbilityIds.Parry))
        {
            return false;
        }
        return true;
    }

    public override void ActivateAbility()
    {
        base.ActivateAbility();
        if (!inCombo)
        {
            if (CanResume())
            {
                // An interrupted combo picked up inside its resume window: jump the clip back to
                // the swing that was about to play instead of restarting from swing 1. Resuming
                // ignores comboCooldown on purpose - the 0.3 s beat belongs to a COMPLETED combo,
                // not to one the player stopped short of.
                StartCombo(true);
                return;
            }
            if (Time.time < comboEndTime + comboCooldown)
            {
                base.EndAbility();
                return;
            }
            StartCombo(false);
        }
        else
        {
            // One press arms exactly one more swing, wherever it lands in the clip (design request
            // 2026-12-12: "one click, one blow; a press while the first attack is being done, then
            // we do the second"). The press has to survive until the NEXT EnableSwordCollider event
            // - that is the swing it arms. The authored ComboWindowOpen/Close events still fire and
            // still flip canReceiveInput; nothing reads that field for buffering anymore.
            bufferedInput = true;
        }

    }

    /// <summary>
    /// True while an interrupted combo can still be picked up: a cut left a resume point, the
    /// window is open, and the Attack layer was located (a cut that could not find it leaves no
    /// resume point, so the combo simply restarts from swing 1 - warned once in CacheAttackLayer).
    /// </summary>
    bool CanResume()
    {
        return resumePending && Time.time <= resumeWindowEnd && attackLayerIndex >= 0;
    }

    void StartCombo(bool resume)
    {

        if (!animator.GetBool("Grounded") || animator.GetBool("Dash"))
        {
            return;
        }
        inCombo = true;
        comboIndex = resume ? resumeComboIndex : 0;
        armedSwing = comboIndex;
        resumePending = false;
        // Position tracking for the cut's capture: every playback - fresh (norm 0) or resumed
        // (the saved norm) - enters at a known place at a known time.
        playbackEntryTime = Time.time;
        playbackEntryNorm = resume ? resumeNorm : 0f;

        animator.SetBool("InCombo", true);
        if (resume)
        {
            // Re-enter the Attack state AT the saved clip position: the resumed swing plays in
            // full and nothing of the following swing shows unless its own press arrives. The
            // hash is "AttackLayer.Attack" - Animator.Play wants the layer-qualified name. The
            // fresh path keeps SetTrigger: the AnyState transition restarts the clip from 0.
            animator.Play(attackStateHash, attackLayerIndex, resumeNorm);
        }
        else
        {
            animator.SetTrigger("Attack");
        }
        // The movement lock normally arrives with the clip's DisableInputPlayer event at t=0 -
        // which a resumed playback never reaches. Take it here instead; locks are set-based per
        // holder, so the fresh path's t=0 event is an idempotent no-op (InputController says so).
        InputController.AcquireInputLock(owner, AbilityIds.LightAttack);
        weaponController.EquipWeapon();
    }

    void EndCombo()
    {
        inCombo = false;
        comboIndex = 0;
        bufferedInput = false;
        comboEndTime = Time.time;
        if (!animator.GetBool("IsStrafing"))
        {
            weaponController.UnequipWeapon();
        }
        InputController.ReleaseInputLock(owner, AbilityIds.LightAttack);
        characterController.Move(Vector3.zero);
        animator.SetBool("InCombo", false);
    }
    public override void CancelAbility()
    {
        base.CancelAbility();
        // A cancelled combo is dead, not interrupted: dash, guard-hit and death paths must not
        // let the next click jump back into a swing the cancel just took away.
        resumePending = false;
        if (inCombo)
        {
            canReceiveInput = false;
            inCombo = false;
            EndCombo();
        }
        animator.SetBool("InCombo", false);
        attackAssistActive = false;
        if (attackAssistCoroutine != null)
        {
            controller.StopCoroutine(attackAssistCoroutine);
        }
        DisableSwordCollider();
    }

    public override void EndAbility()
    {
        base.EndAbility();
        EndCombo();
    }

    private Vector3 GetAimDirection()
    {
        Vector2 move = starterInputs != null ? starterInputs.move : Vector2.zero;

        if (move.sqrMagnitude < 0.0001f)
        {
            return owner.transform.forward;
        }

        Camera cam = Camera.main;
        Vector3 camForward = cam.transform.forward;
        Vector3 camRight = cam.transform.right;
        camForward.y = 0f;
        camRight.y = 0f;
        camForward.Normalize();
        camRight.Normalize();

        return (camForward * move.y + camRight * move.x).normalized;
    }

    void CaptureAttackIntent()
    {
        attackDirection = GetAimDirection();
        attackTarget = FindTargetInRectangle(attackDirection);

        if (attackTarget != null)
        {
            attackDestination = CalculateAttackPoint(attackTarget);
        }
        else
        {
            attackDestination = owner.transform.position + attackDirection * dashDefaultDistance;
        }
    }

    Vector3 CalculateAttackPoint(Transform target)
    {
        Vector3 direction = (target.position - owner.transform.position).normalized;

        Vector3 point = target.position - direction * dashStopDistance;

        point.y = owner.transform.position.y;

        return point;
    }

    Transform FindTargetInRectangle(Vector3 forward)
    {
        Vector3 origin = owner.transform.position;

        Transform best = null;
        float bestScore = Mathf.Infinity;

        Collider[] hits = Physics.OverlapBox(
            origin + forward * (forwardDistanceRay / 2f),
            new Vector3(lateralDistanceRay, 1f, forwardDistanceRay / 2f),
            Quaternion.LookRotation(forward),
            enemyLayer
        );

        DrawDebugRectangle(origin, forward);

        foreach (var hit in hits)
        {
            Vector3 toTarget = hit.transform.position - origin;
            toTarget.y = 0f;
            float distance = toTarget.magnitude;
            float angle = Vector3.Angle(forward, toTarget.normalized);

            float score = distance + angle * 0.1f;

            if (score < bestScore)
            {
                bestScore = score;
                best = hit.transform;
            }
        }

        return best;
    }

    IEnumerator AttackAssist()
    {
        while (attackAssistActive)
        {
            Vector3 destination;
            Vector3 lookDirection;

            if (attackTarget != null)
            {
                destination = CalculateAttackPoint(attackTarget);
                lookDirection = attackTarget.position - owner.transform.position;
            }
            else
            {
                destination = attackDestination;
                lookDirection = attackDirection;
            }

            Vector3 direction = destination - owner.transform.position;
            direction.y = 0;
            lookDirection.y = 0f;

            if (direction.sqrMagnitude > 0.001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(lookDirection);

                owner.transform.rotation = Quaternion.Slerp(owner.transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);
            }

            float step = attackAssistSpeed * Time.deltaTime;
            float distance = direction.magnitude;

            if (distance < 0.05f)
            {
                yield return null;
                continue;
            }

            step = Mathf.Min(step, distance);
            characterController.Move(direction.normalized * step + Vector3.down * 0.05f);
            yield return null;
        }

        attackAssistCoroutine = null;
    }

    void DrawDebugRectangle(Vector3 origin, Vector3 forward)
    {
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        Vector3 originRaised = origin + Vector3.up * 0.1f;

        // Las 4 esquinas del rectangulo
        Vector3 frontLeft = originRaised + forward * forwardDistanceRay - right * lateralDistanceRay;
        Vector3 frontRight = originRaised + forward * forwardDistanceRay + right * lateralDistanceRay;
        Vector3 backLeft = originRaised - right * lateralDistanceRay;
        Vector3 backRight = originRaised + right * lateralDistanceRay;

        // Lados del rectangulo
        Debug.DrawLine(backLeft, frontLeft, Color.cyan, 2f);
        Debug.DrawLine(backRight, frontRight, Color.cyan, 2f);
        Debug.DrawLine(backLeft, backRight, Color.cyan, 2f);
        Debug.DrawLine(frontLeft, frontRight, Color.cyan, 2f);

        // Linea central hacia delante
        Debug.DrawRay(originRaised, forward * forwardDistanceRay, Color.yellow, 2f);
    }

    // Animation Events
    public void ComboWindowOpen()
    {
        canReceiveInput = true;
    }

    public void ComboWindowClose()
    {
        canReceiveInput = false;
    }

    public void CanHaveInput()
    {
        if (bufferedInput)
        {
            StartCombo(false);
            bufferedInput = false;
            return;
        }
        resumePending = false;
        EndAbility();
        InputController.ReleaseInputLock(owner, AbilityIds.LightAttack);
        characterController.Move(Vector3.zero);
    }

    /// <summary>
    /// Animation event (Attack_2 / Attack_3 / PlayerAttack, via AbilityAnimationBridge.DisableInputPlayer):
    /// the swing owns the lock, and every way out of it (CanHaveInput, EndCombo, CancelAbility) releases it.
    /// A clip that gets cut short is now safe - the combo releases on cancel, and disabling the character
    /// releases even if nothing else does (T-001).
    /// </summary>
    public void DisableInput()
    {
        InputController.AcquireInputLock(owner, AbilityIds.LightAttack);
    }


    public void EnableSwordCollider()
    {
        // The swing armed by THIS activation lands without a press of its own (fresh combo:
        // swing 1; resumed combo: the swing the clip jumped back to). Every later swing in the
        // same continuous playback consumes one buffered press. The unarmed-swing cut normally
        // happens earlier - at DisableSwordCollider - so this guard is the defensive backstop.
        if (comboIndex != armedSwing)
        {
            if (!bufferedInput)
            {
                EndAbility();
                return;
            }
            bufferedInput = false;
        }

        weaponController.SetComboNumber(comboIndex);
        comboIndex++;
        weaponController.EnableCollision();
        characterSFX.SpawnRandomSFX(SFXType.Attack);
    }

    public void DisableSwordCollider()
    {
        weaponController.DisableCollision();

        // THE PER-SWING DECISION (pass 2, 2026-12-12). This event fires at the end of every
        // swing's hitbox window - the earliest hook in PlayerAttack.anim that comes after one
        // swing has fully committed and before the next swing's wind-up is worth showing. Armed
        // (a press buffered during playback) -> the clip simply continues. Unarmed -> cut HERE,
        // so no part of the unpressed swing shows, and while swings remain, remember the clip
        // position: the next click inside the resume window jumps straight back to this spot and
        // replays the swing that was about to play. After the last swing there is nothing to
        // resume into, so the combo completes and the regular 0.3 s beat applies.
        if (!inCombo) return;      // CancelAbility's cleanup call - the combo is already out
        if (bufferedInput) return; // armed - the clip continues on its own
        // Grace after entering (see entryGrace): a resumed landing near an event boundary must
        // not re-cut in the same breath and save the same position again.
        if (Time.time < playbackEntryTime + entryGrace) return;

        if (comboIndex >= totalSwings)
        {
            resumePending = false;
            EndAbility();
            return;
        }

        CacheAttackLayer();
        if (attackLayerIndex >= 0)
        {
            // The position is COMPUTED, not read - measured 12/12/2026 with a play-mode probe:
            // after a resume entry via Animator.Play(hash, layer, norm), GetCurrentAnimatorStateInfo
            // ().normalizedTime reads back the ENTRY value for the whole playback (the cut after a
            // resumed swing captured the same norm bit-identically), so every resume jumped to the
            // same early spot - the "fragment of the first swing, nothing after" play-test bug -
            // and the chain collapsed. `length` is a static state property and reads fine
            // (2.7949 s = the 3.6333 s clip at the state's 1.3x speed), and the playhead advances
            // at exactly 1/length of normalizedTime per real-time second:
            //     now = entry + elapsed / length
            // Fresh (trigger) playbacks satisfy the same formula with entry 0, so one path covers
            // both - and it matched the old live read exactly on the first cut (0.564/2.7949 =
            // 0.2019), which is how the stale-read signature was pinned down.
            float len = animator.GetCurrentAnimatorStateInfo(attackLayerIndex).length;
            float elapsed = Time.time - playbackEntryTime;
            resumeNorm = len > 0.0001f ? Mathf.Clamp01(playbackEntryNorm + elapsed / len) : playbackEntryNorm;
            resumeComboIndex = comboIndex;   // the swing that would have played next
            resumePending = true;
            resumeWindowEnd = Time.time + resumeWindow;
        }
        EndAbility();
    }

    /// <summary>
    /// Locates the AttackLayer and caches it plus the layer-qualified state hash
    /// ("AttackLayer.Attack") that Animator.Play needs - the runtime Animator has no other way
    /// in, and Play wants the full path, not the bare state name. Identity is verified against
    /// the motion actually playing right now (this is called from a DisableSwordCollider event,
    /// which only PlayerAttack.anim carries): a layer that exists but is not playing the combo
    /// clip degrades to "restart from swing 1", warned once.
    /// </summary>
    void CacheAttackLayer()
    {
        if (attackLayerIndex >= 0) return;

        int layer = animator.GetLayerIndex(AttackLayerName);
        if (layer < 0)
        {
            WarnNoAttackLayer($"there is no layer named '{AttackLayerName}'");
            return;
        }

        AnimatorClipInfo[] clips = animator.GetCurrentAnimatorClipInfo(layer);
        foreach (var info in clips)
        {
            if (info.clip != null && info.clip.name == ComboClipName)
            {
                attackLayerIndex = layer;
                attackStateHash = Animator.StringToHash(AttackLayerName + "." + AttackStateName);
                return;
            }
        }

        WarnNoAttackLayer($"layer '{AttackLayerName}' is not playing '{ComboClipName}' right now");
    }

    void WarnNoAttackLayer(string why)
    {
        if (warnedNoAttackLayer) return;
        warnedNoAttackLayer = true;
        Debug.LogWarning($"{owner.name}'s animator {why}, so an interrupted combo cannot resume " +
            "mid-clip: the next click restarts from swing 1. Check the AttackLayer / Attack state " +
            "and the PlayerAttack motion on PlayerAnimator.", owner);
    }

    public void StartAttackAssist()
    {
        // The old cut lived here ("if (!bufferedInput && comboIndex != 0) EndAbility()", t=1.7 s of
        // PlayerAttack.anim) and is what made ONE click deliver TWO blows. The cut now lives in
        // DisableSwordCollider - the end of every swing's hitbox window (pass 2, 2026-12-12) - so
        // the lunge makes no decisions anymore. The "bufferedInput = false" reset that used to sit
        // here is gone too: a press made between two swings must survive to arm the next
        // EnableSwordCollider instead of being eaten by the lunge.
        attackAssistActive = true;
        if (attackAssistCoroutine != null)
            controller.StopCoroutine(attackAssistCoroutine);

        CaptureAttackIntent();
        attackAssistCoroutine = controller.StartCoroutine(AttackAssist());
    }

    public void EndAttackAssist()
    {
        attackAssistActive = false;
        if (attackAssistCoroutine != null)
        {
            controller.StopCoroutine(attackAssistCoroutine);
            attackAssistCoroutine = null;
        }
    }
}

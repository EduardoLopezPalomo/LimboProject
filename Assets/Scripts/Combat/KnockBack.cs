using System.Collections;
using StarterAssets;
using UnityEngine;

public class KnockBack : MonoBehaviour
{
    public float KnockBackOffsetTime = 2f;

    [HideInInspector] public bool NotMove = false;

    private bool CanKnockBack = true;
    private MakeInvincible makeInvincible;
    private AbilityHolder abilityHolder;
    private Animator animator;
    private Vector3 direction;

    void Start()
    {
        animator = GetComponent<Animator>();
        makeInvincible = GetComponent<MakeInvincible>();
        abilityHolder = GetComponent<AbilityHolder>();
    }

    public void StartKnockBackCounter()
    {
        if (!CanKnockBack) return;
        NotMove = false;
        animator.SetTrigger("KnockBack");
        // T-078: the clip locks ALL player input for ~1.29 s (DisableInput@0, EnableInput@end,
        // 1.5x speed). The stagger IS the intended punishment - the counter stays dodgeable because
        // PlayerWeaponDamage.CounterInputRelease releases this lock EARLY (the countered enemy
        // profile counterAttackDuration -
        // counterDodgeWindow after the counter). If you touch this trigger, keep that release alive.
        if (abilityHolder.HasAbility(AbilityIds.LightAttack))
        {
            abilityHolder.CancelAbility(AbilityIds.LightAttack);
        }

        StartCoroutine(Timer(true));
    }


    public void StartKnockBack()
    {
        if (!CanKnockBack) return;
        NotMove = false;
        animator.SetTrigger("KnockBack");
        abilityHolder.CancelAllAbility();
        StartCoroutine(Timer(false));
    }

    public void KnockBackWithoutInv()
    {
        if (!CanKnockBack) return;
        NotMove = true;
        animator.SetTrigger("KnockBack");
        abilityHolder.CancelAllAbility();
    }


    private IEnumerator Timer(bool counter)
    {
        if (CompareTag("Player") && !counter)
        {
            makeInvincible.SetInvincible(true);
        }

        CanKnockBack = false;
        float elapsed = 0f;

        yield return null;

        if (CompareTag("Player"))
        {
            if (abilityHolder.IsAbilityActive(AbilityIds.Parry))
            {
                abilityHolder.CancelAbility(AbilityIds.Parry);
            }
        }

        while (elapsed < KnockBackOffsetTime)
        {
            elapsed += Time.deltaTime;

            yield return null;
        }
        CanKnockBack = true;
        if (CompareTag("Player"))
        {
            if (abilityHolder.IsAbilityActive(AbilityIds.Parry))
            {
                abilityHolder.CancelAbility(AbilityIds.Parry);
            }
            makeInvincible.SetInvincible(false);
        }
    }
}

using UnityEngine;
using System;

[CreateAssetMenu(menuName = "AbilitySystem/Responses/ResistanceResponse")]
public class ResistanceResponse : AttributeResponse
{
    public override void OnAttributeChanged(GameplayAttributeInstance attributeInstance, float oldValue, AttributeSystem owner, bool CanResponse, float duration = 0f)
    {
        if (attributeInstance.CurrentValue <= 0 && CanResponse)
        {
            KnockBack knockBack = owner.GetComponent<KnockBack>();
            if (knockBack != null)
            {
                knockBack.KnockBackWithoutInv();
            }

        }

        if (owner.gameObject.CompareTag("Enemy"))
        {
            EnemyUIbridge UI = owner.GetComponent<EnemyUIbridge>();
            if (UI != null)
            {
                UI.ShowResistance();
            }
            if (attributeInstance.CurrentValue <= 0)
            {
                var enemy = owner.GetComponent<EnemyGraphBridge>();
                if (enemy)
                {
                    enemy.SetVulnerable();
                }

                // The guard broke on THIS change (it was up, now it is down): one burst of confused
                // stars above the head for the stun. The oldValue gate is what stops a re-spawn every
                // frame - OnAttributeChanged also fires on the recovery ticks and on extra hits that
                // land while already at 0 - and SpawnVFX is a no-op where no Stun definition is wired.
                if (oldValue > 0f)
                {
                    CharacterVFX vfx = owner.GetComponent<CharacterVFX>();
                    if (vfx != null)
                    {
                        vfx.SpawnVFX(VFXType.Stun);
                    }
                }
            }
        }
    }
}

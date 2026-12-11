using UnityEngine;

namespace WildPoly.AnimatedAnimals
{
    public class PodiumPreview : MonoBehaviour
    {
        public Transform spawnTransform;
        public AnimationButtonConstructor animationButtonConstructor;
        public float animalRotationOffset = 0;

        public void PreviewCreature(Creature creature)
        {
            if (spawnTransform == null || creature == null || creature.modelPrefab == null)
                return;

            ClearSpawnedCreatures();

            GameObject creatureObject = Instantiate(creature.modelPrefab, spawnTransform);
            creatureObject.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, animalRotationOffset, 0f));
            creatureObject.transform.localScale = new Vector3(creature.scale, creature.scale, creature.scale);

            if (!animationButtonConstructor)
                return;

            if (creatureObject.TryGetComponent(out Animator anim))
            {
                if (creature.overrideAnimator)
                    anim.runtimeAnimatorController = creature.overrideAnimator;

                animationButtonConstructor.LoadCreatureAnimations(anim);
            }
            else
            {
                animationButtonConstructor.LoadCreatureAnimations(null);
            }

            animationButtonConstructor.ConstructButtons();
        }

        public void ClearSpawnedCreatures()
        {
            if (spawnTransform == null)
                return;

            for (var i = spawnTransform.childCount - 1; i >= 0; i--)
                Destroy(spawnTransform.GetChild(i).gameObject);
        }
    }
}
using UnityEngine;

namespace WildPoly.AnimatedAnimals
{
    [CreateAssetMenu(fileName = "Creature", menuName = "WildPoly Studio/Animal Creature", order = 1)]
    public class Creature : ScriptableObject
    {
        public string DisplayName;
        public GameObject modelPrefab;
        public Sprite previewImage;
        public RuntimeAnimatorController overrideAnimator;
        public float scale;
        public AnimalHabitat habitat;
    }
}
using UnityEngine;
using UnityEngine.UI;

namespace WildPoly.AnimatedAnimals
{
    public class AnimationButton : MonoBehaviour
    {
        public Text animationName;

        private static readonly Color NormalTextColor = new(0.7294118f, 0.7294118f, 0.7294118f, 1f);
        private static readonly Color SelectedTextColor = Color.white;

        public void SetAnimation(string stateName)
        {
            if (animationName != null)
                animationName.text = AnimationNaming.FormatDisplayName(stateName);
        }

        public void SetSelected(bool selected)
        {
            if (animationName == null)
                return;

            animationName.color = selected ? SelectedTextColor : NormalTextColor;
        }
    }
}

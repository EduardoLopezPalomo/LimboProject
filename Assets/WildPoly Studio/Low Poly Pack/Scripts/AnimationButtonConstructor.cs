using System.Collections.Generic;
using System.Linq;
#if UNITY_EDITOR
using UnityEditor.Animations;
#endif
using UnityEngine;
using UnityEngine.UI;

namespace WildPoly.AnimatedAnimals
{
    public class AnimationButtonConstructor : MonoBehaviour
    {
        public GameObject buttonPrefab;
        public Transform buttonParent;
        public float animationTransitionTime = 0.3f;

        private Animator creatureAnimator;
        private readonly List<AnimationButton> animationButtons = new();
        private readonly List<string> creatureAnimatorStates = new();
        private int selectedIndex = -1;

#if UNITY_EDITOR
        private void ExtractNonEmptyStatesFromStateMachine(AnimatorStateMachine stateMachine, Dictionary<AnimationClip, AnimationClip> overrides, List<string> stateNames)
        {
            foreach (ChildAnimatorState childState in stateMachine.states)
            {
                AnimationClip clip = childState.state.motion as AnimationClip;
                if (clip != null)
                {
                    if (overrides.TryGetValue(clip, out AnimationClip overrideClip))
                        clip = overrideClip;

                    if (clip != null && !string.IsNullOrEmpty(clip.name))
                        stateNames.Add(childState.state.name);
                }
            }

            foreach (ChildAnimatorStateMachine childStateMachine in stateMachine.stateMachines)
                ExtractNonEmptyStatesFromStateMachine(childStateMachine.stateMachine, overrides, stateNames);
        }

        private void ExtractStatesFromStateMachine(AnimatorStateMachine stateMachine, List<string> stateList)
        {
            foreach (ChildAnimatorState childState in stateMachine.states)
                stateList.Add(childState.state.name);

            foreach (ChildAnimatorStateMachine childStateMachine in stateMachine.stateMachines)
                ExtractStatesFromStateMachine(childStateMachine.stateMachine, stateList);
        }
#endif

        public void LoadCreatureAnimations(Animator animator)
        {
#if UNITY_EDITOR
            if (animator == null)
            {
                creatureAnimatorStates.Clear();
                creatureAnimator = null;
                return;
            }

            if (animator.runtimeAnimatorController is AnimatorController controller)
            {
                List<string> allStates = new();

                foreach (AnimatorControllerLayer layer in controller.layers)
                    ExtractStatesFromStateMachine(layer.stateMachine, allStates);

                creatureAnimatorStates.Clear();
                creatureAnimatorStates.AddRange(allStates);
            }
            else if (animator.runtimeAnimatorController is AnimatorOverrideController overrideController)
            {
                RuntimeAnimatorController baseController = overrideController.runtimeAnimatorController;
                if (baseController == null)
                {
                    Debug.LogError("The override controller doesn't have a valid base controller.");
                    return;
                }

                AnimatorController animatorController = baseController as AnimatorController;
                if (animatorController == null)
                {
                    Debug.LogError("The base controller is not an AnimatorController.");
                    return;
                }

                List<KeyValuePair<AnimationClip, AnimationClip>> overrideList = new List<KeyValuePair<AnimationClip, AnimationClip>>();
                overrideController.GetOverrides(overrideList);
                Dictionary<AnimationClip, AnimationClip> overrides = overrideList.ToDictionary(pair => pair.Key, pair => pair.Value);
                List<string> nonEmptyStateNames = new();

                foreach (AnimatorControllerLayer layer in animatorController.layers)
                    ExtractNonEmptyStatesFromStateMachine(layer.stateMachine, overrides, nonEmptyStateNames);

                creatureAnimatorStates.Clear();
                creatureAnimatorStates.AddRange(nonEmptyStateNames);
            }

            creatureAnimator = animator;
#endif
        }

        public void ConstructButtons()
        {
#if UNITY_EDITOR
            foreach (var button in animationButtons)
            {
                if (button != null)
                    Destroy(button.gameObject);
            }

            animationButtons.Clear();
            selectedIndex = -1;

            for (var i = 0; i < creatureAnimatorStates.Count; i++)
            {
                var state = creatureAnimatorStates[i];
                var buttonIndex = i;
                var animationButton = Instantiate(buttonPrefab, buttonParent).GetComponent<AnimationButton>();
                animationButton.SetAnimation(state);
                animationButton.SetSelected(false);

                var button = animationButton.GetComponent<Button>();
                if (button != null)
                {
                    button.transition = Selectable.Transition.None;
                    button.onClick.AddListener(() => SelectAnimation(buttonIndex));
                }

                animationButtons.Add(animationButton);
            }

            var initialIndex = GetInitialAnimationIndex();
            if (initialIndex >= 0)
                SelectAnimation(initialIndex);
#endif
        }

#if UNITY_EDITOR
        private int GetInitialAnimationIndex()
        {
            if (animationButtons.Count == 0)
                return -1;

            var defaultStateName = GetDefaultStateName(creatureAnimator);
            if (!string.IsNullOrEmpty(defaultStateName))
            {
                var defaultIndex = creatureAnimatorStates.IndexOf(defaultStateName);
                if (defaultIndex >= 0)
                    return defaultIndex;
            }

            return 0;
        }

        private static string GetDefaultStateName(Animator animator)
        {
            if (animator == null)
                return null;

            AnimatorController controller = null;
            if (animator.runtimeAnimatorController is AnimatorController directController)
                controller = directController;
            else if (animator.runtimeAnimatorController is AnimatorOverrideController overrideController)
                controller = overrideController.runtimeAnimatorController as AnimatorController;

            if (controller == null || controller.layers.Length == 0)
                return null;

            return controller.layers[0].stateMachine.defaultState?.name;
        }
#endif

        private void SelectAnimation(int index)
        {
            if (index < 0 || index >= animationButtons.Count || index >= creatureAnimatorStates.Count)
                return;

            selectedIndex = index;

            for (var i = 0; i < animationButtons.Count; i++)
                animationButtons[i].SetSelected(i == selectedIndex);

            if (creatureAnimator != null)
                creatureAnimator.CrossFadeInFixedTime(creatureAnimatorStates[index], animationTransitionTime);
        }
    }
}

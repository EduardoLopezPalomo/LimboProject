using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WildPoly.AnimatedAnimals
{
    [RequireComponent(typeof(RectTransform))]
    [RequireComponent(typeof(Button))]
    public class ToggleLabelStrip : MonoBehaviour
    {
        enum VisualState
        {
            Normal,
            Highlighted,
            Pressed
        }

        [SerializeField] RectTransform stripRect;
        [SerializeField] Image stripImage;
        [SerializeField] Image iconImage;
        [SerializeField] Text labelText;
        [SerializeField] Button button;
        [SerializeField] float stripWidth = 250f;
        [SerializeField] float stripHeight = 50f;
        [SerializeField] float stripIconOverlap = 12f;
        [SerializeField] int labelFontSize = 28;
        [SerializeField] Color stripNormalColor = new Color(0.04f, 0.04f, 0.04f, 1f);
        [SerializeField] Color stripHoverColor = new Color(0.18f, 0.18f, 0.18f, 1f);
        [SerializeField] Color stripPressedColor = new Color(0.01f, 0.01f, 0.01f, 1f);
        [SerializeField] Color iconNormalColor = Color.white;
        [SerializeField] Color iconHoverColor = new Color(0.82f, 0.82f, 0.82f, 1f);
        [SerializeField] Color iconPressedColor = new Color(0.65f, 0.65f, 0.65f, 1f);

        bool hasLabel;
        readonly List<RaycastResult> raycastResults = new List<RaycastResult>();

        void Awake()
        {
            if (button == null)
                button = GetComponent<Button>();

            if (stripRect == null || labelText == null)
                return;

            hasLabel = !string.IsNullOrWhiteSpace(labelText.text);

            if (!hasLabel)
            {
                stripRect.gameObject.SetActive(false);
                if (button != null)
                {
                    button.transition = Selectable.Transition.ColorTint;
                    if (iconImage != null)
                        button.targetGraphic = iconImage;
                }

                return;
            }

            if (button != null)
            {
                button.transition = Selectable.Transition.None;
                if (iconImage != null)
                    button.targetGraphic = iconImage;
            }

            var root = (RectTransform)transform;
            var onLeftEdge = root.anchorMin.x < 0.5f;

            stripRect.anchorMin = new Vector2(0.5f, 0.5f);
            stripRect.anchorMax = new Vector2(0.5f, 0.5f);
            stripRect.sizeDelta = new Vector2(stripWidth, stripHeight);
            stripRect.pivot = onLeftEdge ? new Vector2(0f, 0.5f) : new Vector2(1f, 0.5f);
            stripRect.anchoredPosition = onLeftEdge
                ? new Vector2(-stripIconOverlap, 0f)
                : new Vector2(stripIconOverlap, 0f);

            labelText.fontSize = labelFontSize;
            labelText.alignment = TextAnchor.MiddleCenter;

            var textRect = labelText.rectTransform;
            textRect.offsetMin = new Vector2(16f, 0f);
            textRect.offsetMax = new Vector2(-16f, 0f);

            if (stripImage != null)
            {
                stripImage.raycastTarget = true;
                stripImage.color = stripNormalColor;
            }

            if (iconImage != null)
            {
                iconImage.raycastTarget = true;
                iconImage.color = iconNormalColor;
            }

            labelText.color = iconNormalColor;

            ApplyVisualState(VisualState.Normal);
        }

        void Update()
        {
            if (!hasLabel || button == null || !button.interactable)
                return;

            var isOver = IsPointerOverButton();
            var isPressed = isOver && PointerInput.IsPressed;
            ApplyVisualState(isPressed ? VisualState.Pressed : isOver ? VisualState.Highlighted : VisualState.Normal);
        }

        bool IsPointerOverButton()
        {
            var eventSystem = EventSystem.current;
            if (eventSystem == null)
                return false;

            if (!PointerInput.TryGetPointerPosition(out var pointerPosition))
                return false;

            var pointerData = new PointerEventData(eventSystem) { position = pointerPosition };
            raycastResults.Clear();
            eventSystem.RaycastAll(pointerData, raycastResults);

            foreach (var result in raycastResults)
            {
                var hit = result.gameObject.transform;
                if (hit == transform || hit.IsChildOf(transform))
                    return true;
            }

            return false;
        }

        void ApplyVisualState(VisualState state)
        {
            if (stripImage != null)
            {
                stripImage.color = state switch
                {
                    VisualState.Highlighted => stripHoverColor,
                    VisualState.Pressed => stripPressedColor,
                    _ => stripNormalColor
                };
            }

            if (iconImage != null)
            {
                iconImage.color = state switch
                {
                    VisualState.Highlighted => iconHoverColor,
                    VisualState.Pressed => iconPressedColor,
                    _ => iconNormalColor
                };
            }

            if (labelText != null)
            {
                labelText.color = state switch
                {
                    VisualState.Highlighted => iconHoverColor,
                    VisualState.Pressed => iconPressedColor,
                    _ => iconNormalColor
                };
            }
        }
    }
}

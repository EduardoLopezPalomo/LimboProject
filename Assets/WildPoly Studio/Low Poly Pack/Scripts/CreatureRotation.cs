using UnityEngine;

namespace WildPoly.AnimatedAnimals
{
    public class CreatureRotation : MonoBehaviour
    {
        public float rotationSpeed = 20;
        private bool rotation = false;
        private float cursorPos;

        private void Update()
        {
            Rotate();
        }

        private void Rotate()
        {
            if (PointerInput.WasReleasedThisFrame)
            {
                rotation = false;
            }

            if (PointerInput.WasPressedThisFrame)
            {
                cursorPos = PointerInput.Position.x;
                rotation = true;
            }

            if (rotation)
            {
                float newCursorPos = PointerInput.Position.x;
                float cursorDifference = newCursorPos - cursorPos;
                cursorPos = newCursorPos;

                transform.Rotate(Vector3.up, -cursorDifference * rotationSpeed * Time.deltaTime);
            }
        }
    }
}
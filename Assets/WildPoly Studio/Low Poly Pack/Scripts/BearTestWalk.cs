using UnityEngine;

namespace WildPoly.AnimatedAnimals
{
    public class BearTestWalk : MonoBehaviour
    {
        public float walkSpeed = 1.5f;     // meters per second
        public float turnSpeed = 90f;      // degrees per second
        public float walkDistance = 5f;    // distance before turning around

        private Animator animator;
        private float distanceWalked;
        private bool turning;
        private float targetAngle;

        void Start()
        {
            // The Animator lives on the visual child, so find it there
            animator = GetComponentInChildren<Animator>();
            animator.applyRootMotion = false;
            animator.SetBool("IsWalking", true);
        }

        void Update()
        {
            if (turning)
            {
                // Rotate 180 degrees, then resume walking
                transform.Rotate(0f, turnSpeed * Time.deltaTime, 0f);
                targetAngle -= turnSpeed * Time.deltaTime;
                if (Mathf.Abs(targetAngle) < 0.5f)
                {
                    turning = false;
                    distanceWalked = 0f;
                }
                return;
            }

            // Move the root forward
            float step = walkSpeed * Time.deltaTime;
            transform.Translate(Vector3.forward * step, Space.Self);
            distanceWalked += step;

            // Turn around after walking the set distance
            if (distanceWalked >= walkDistance)
            {
                turning = true;
                targetAngle = 180f;
            }
        }
    }
}

using UnityEngine;
using UnityEngine.Serialization;

public class TutorialExitBlocker : MonoBehaviour
{
    [FormerlySerializedAs("actualGoal")]
    [SerializeField] private KillGoal currentGoal;
    [FormerlySerializedAs("colliderBloqueo")]
    [SerializeField] private Collider blockCollider;   // Solid, physically blocks the exit
    [FormerlySerializedAs("colliderAviso")]
    [SerializeField] private Collider warningTrigger;      // Trigger, slightly before the block
    [FormerlySerializedAs("tituloNotificacion")]
    [SerializeField] private string notificationTitle = "Aún quedan enemigos por derrotar";
    [FormerlySerializedAs("cooldownAviso")]
    [SerializeField] private float warningCooldown = 5f;    // avoid spamming the notification if you stay here

    private float lastWarningTime = -999f;

    private void OnEnable()
    {
        Goals.OnGoalCompleted += CheckState;
    }

    private void OnDisable()
    {
        Goals.OnGoalCompleted -= CheckState;
    }

    private void Start()
    {
        CheckState(); // in case the goal was already completed when the scene loaded
    }

    private void CheckState()
    {
        if (currentGoal.completed)
            blockCollider.enabled = false;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player")) return;
        if (currentGoal.completed) return;
        if (Time.time - lastWarningTime < warningCooldown) return;

        lastWarningTime = Time.time;
        GameplayWarning.Show(notificationTitle);
    }
}
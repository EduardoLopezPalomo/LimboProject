using UnityEngine;

public class EnemyPlayerDetection : MonoBehaviour
{
    public float maxDetectionDistance = 10f;
    private bool playerDetected = false;
    private GameObject player;

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            player = other.gameObject;
            playerDetected = true;
        }
    }
    void Update()
    {
        if (playerDetected)
        {
            // Destroyed players read as null in Unity; reset before touching player.transform.
            // ResetDetection also clears the cached reference.
            if (player == null)
            {
                ResetDetection();
                return;
            }
            float distanceToPlayer = Vector3.Distance(transform.position, player.transform.position);
            if (distanceToPlayer >= maxDetectionDistance)
            {
                ResetDetection();
            }
        }
    }
    public bool IsPlayerDetected()
    {
        return playerDetected;
    }

    public void ResetDetection()
    {
        player = null;
        playerDetected = false;
    }
}

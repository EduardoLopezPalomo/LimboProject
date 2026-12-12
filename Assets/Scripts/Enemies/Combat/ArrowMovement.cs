using System;
using UnityEngine;

public class ArrowMovement : MonoBehaviour
{
    public float InitialSpeed = 20f;

    [Tooltip("Layers whose contacts do NOT stop the arrow (T-087 option B): authored on the prefabs as Wall + Mountain (trees, bushes, mountain clutter) plus EnemyDetection (the detection volumes). Everything else solid, and the Player's own collider, still stops it.")]
    public LayerMask nonBlockingLayers;
    
    private Rigidbody rb;
    private GameObject owner;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }
    public void Init(GameObject owner)
    {
        this.owner = owner;
        
        Collider[] ownerColliders = owner.GetComponentsInChildren<Collider>();
        Collider myCollider = GetComponent<Collider>();

        foreach (var col in ownerColliders)
        {
            Physics.IgnoreCollision(myCollider, col);
        }
    }
    
    public void Shoot(Vector3 direction)
    {
        rb.linearVelocity = direction.normalized * InitialSpeed;
    }

    void FixedUpdate()
    {
        if (rb.linearVelocity.magnitude > 0.1f)
        {
            transform.forward = rb.linearVelocity.normalized;
        }
    }
    
    void OnTriggerEnter(Collider other)
    {
        if (owner != null && other.transform.IsChildOf(owner.transform)) return;

        // T-087 option B: the arrow stops only on MEANINGFUL contact. Layers authored on
        // nonBlockingLayers let the arrow fly through the scenery that used to swallow every shot
        // whose line clipped a tree or a bush (measured 12/12/2026: trees are SOLID colliders on
        // layer Wall, bushes on Mountain, so soft/hard is a layer question, not a trigger question).
        // Everything else - solid geometry, the Player's collider, unknown volumes - stops it. The
        // Player contact is the hit: LightningDamage applies the damage on the same trigger, and
        // Destroy defers to end of frame, so the damage still lands.
        if (((1 << other.gameObject.layer) & nonBlockingLayers) != 0) return;

        Destroy(gameObject);
    }
}

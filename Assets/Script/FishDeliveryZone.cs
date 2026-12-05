using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

// Escape-room objective: carry caught fish into this trigger zone (e.g. by the
// campfire). Each unique caught fish that enters counts once; when the required
// number is delivered, onAllDelivered fires (wire it to open a door / gate, show
// a win object, etc.). Put this on a GameObject with a trigger Collider.
[RequireComponent(typeof(Collider))]
public class FishDeliveryZone : MonoBehaviour
{
    [Tooltip("0 = auto: count every FishSwim in the scene at start.")]
    [SerializeField] private int requiredCount = 0;
    [SerializeField] private bool requireCaught = true;
    [SerializeField] private AudioClip deliverSound;
    [SerializeField] private AudioClip completeSound;
    [SerializeField] private UnityEvent onAllDelivered;

    private readonly HashSet<FishSwim> delivered = new HashSet<FishSwim>();
    private int required;
    private bool completed;

    public int DeliveredCount => delivered.Count;
    public int Required => required;
    public bool IsComplete => completed;
    public event System.Action<FishSwim> FishDelivered;

    private void Start()
    {
        required = requiredCount > 0
            ? requiredCount
            : FindObjectsByType<FishSwim>(FindObjectsSortMode.None).Length;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (completed)
            return;

        FishSwim fish = other.GetComponentInParent<FishSwim>();
        if (fish == null || delivered.Contains(fish))
            return;
        if (requireCaught && !fish.IsCaught)
            return;

        delivered.Add(fish);
        if (deliverSound != null)
            AudioSource.PlayClipAtPoint(deliverSound, transform.position);

        if (delivered.Count >= required)
        {
            completed = true;
            if (completeSound != null)
                AudioSource.PlayClipAtPoint(completeSound, transform.position);
            onAllDelivered.Invoke();
        }

        FishDelivered?.Invoke(fish);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.3f);
        if (TryGetComponent(out BoxCollider box))
            Gizmos.DrawWireCube(transform.TransformPoint(box.center), Vector3.Scale(box.size, transform.lossyScale));
    }
}

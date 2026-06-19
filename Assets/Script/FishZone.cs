using UnityEngine;

// Shared swim volume for fish. Put one of these on an empty GameObject, position
// it over the water and size it. Every FishSwim auto-finds it (or you can assign
// it explicitly), so you can duplicate fish freely without configuring a swim
// area on each one. The box is centred on this GameObject's position.
public class FishZone : MonoBehaviour
{
    [SerializeField] private Vector3 size = new Vector3(8f, 1.5f, 8f);

    public Vector3 Center => transform.position;
    public Vector3 Size => size;

    public Vector3 RandomPoint()
    {
        Vector3 half = size * 0.5f;
        return transform.position + new Vector3(
            Random.Range(-half.x, half.x),
            Random.Range(-half.y, half.y),
            Random.Range(-half.z, half.z));
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.25f);
        Gizmos.DrawWireCube(transform.position, size);
    }
}

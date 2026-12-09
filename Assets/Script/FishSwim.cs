using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(Rigidbody))]
public class FishSwim : MonoBehaviour
{
    [Header("swim zone ")]
    [SerializeField] private FishZone zone;

    [Header("Swim box ")]
    [SerializeField] private bool useStartAsCenter = true;
    [SerializeField] private Vector3 areaCenter = Vector3.zero;
    [SerializeField] private Vector3 areaSize = new Vector3(6f, 1.5f, 6f);

    [Header("Waypoints (optional)")]
    [SerializeField] private Transform[] waypoints;
    [SerializeField] private int autoWaypointCount = 10;

    [Header("Motion")]
    [SerializeField] private float speed = 0.7f;
    [SerializeField] private float acceleration = 3f;
    [SerializeField] private float turnSpeedDeg = 160f;
    [SerializeField] private float arriveDistance = 0.4f;

    [Header("Pausing")]
    [Range(0f, 1f)]
    [SerializeField] private float pauseChance = 0.4f;
    [SerializeField] private float pauseMin = 0.5f;
    [SerializeField] private float pauseMax = 2.5f;

    [Header("Facing / body")]
    [SerializeField] private Vector3 modelRotationOffset = Vector3.zero;
    [SerializeField] private float wagAmplitudeDeg = 6f;
    [SerializeField] private float wagFrequency = 2.5f;

    [Header("Audio")]
    [SerializeField] private AudioClip catchSound;

    private Rigidbody body;
    private XRGrabInteractable grab;
    private bool hooked;
    private Vector3[] points;
    private int currentIndex;
    private float pauseTimer;
    private Quaternion facing;
    private bool caughtState;
    private Vector3 zoneCenter;
    private Vector3 zoneSize;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        body.isKinematic = false;
        body.useGravity = false;
        facing = transform.rotation;

        if (zone == null)
            zone = FindFirstObjectByType<FishZone>();
        if (zone != null)
        {
            zoneCenter = zone.Center;
            zoneSize = zone.Size;
        }
        else
        {
            zoneCenter = useStartAsCenter ? transform.position : areaCenter;
            zoneSize = areaSize;
        }

        BuildPoints();
        currentIndex = points.Length > 0 ? Random.Range(0, points.Length) : 0;
    }

    private void BuildPoints()
    {
        if (waypoints != null && waypoints.Length > 0)
        {
            points = new Vector3[waypoints.Length];
            for (int i = 0; i < waypoints.Length; i++)
                points[i] = waypoints[i] != null ? waypoints[i].position : zoneCenter;
            return;
        }

        int count = Mathf.Max(2, autoWaypointCount);
        points = new Vector3[count];
        Vector3 half = zoneSize * 0.5f;
        for (int i = 0; i < count; i++)
            points[i] = zoneCenter + new Vector3(
                Random.Range(-half.x, half.x),
                Random.Range(-half.y, half.y),
                Random.Range(-half.z, half.z));
    }

    private void FixedUpdate()
    {
        if (caughtState || hooked)
            return;

        float dt = Time.fixedDeltaTime;

        if (pauseTimer > 0f)
        {
            pauseTimer -= dt;
            body.linearVelocity = Vector3.MoveTowards(body.linearVelocity, Vector3.zero, acceleration * dt);
            body.angularVelocity = Vector3.zero;
            ApplyWag(dt);
            return;
        }

        Vector3 target = points[currentIndex];
        Vector3 toTarget = target - body.position;

        if (toTarget.magnitude < arriveDistance)
        {
            if (Random.value < pauseChance)
                pauseTimer = Random.Range(pauseMin, pauseMax);
            PickNextPoint();
            return;
        }

        Vector3 dir = toTarget.normalized;
        body.linearVelocity = Vector3.MoveTowards(body.linearVelocity, dir * speed, acceleration * dt);
        body.angularVelocity = Vector3.zero;

        Quaternion targetRot = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(modelRotationOffset);
        facing = Quaternion.RotateTowards(facing, targetRot, turnSpeedDeg * dt);
        ApplyWag(dt);
    }

    private void ApplyWag(float dt)
    {
        float wag = Mathf.Sin(Time.time * wagFrequency * 2f * Mathf.PI) * wagAmplitudeDeg;
        body.MoveRotation(facing * Quaternion.Euler(0f, wag, 0f));
    }

    private void PickNextPoint()
    {
        if (points.Length < 2)
            return;
        int next = currentIndex;
        while (next == currentIndex)
            next = Random.Range(0, points.Length);
        currentIndex = next;
    }

    public bool IsCaught => caughtState;
    public bool IsHeld => grab != null && grab.isSelected;

    public void RequireRod()
    {
        if (TryGetComponent(out grab))
        {
            grab.enabled = false;
            grab.throwOnDetach = false;
            grab.selectExited.AddListener(_ =>
            {
                if (!grab.isSelected && caughtState)
                    body.isKinematic = false;
            });
        }
    }

    public void FollowHook(Vector3 position)
    {
        if (!hooked)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            body.detectCollisions = false;
            hooked = true;
        }

        body.position = position;
    }

    public void ReleaseHook(Vector3 position)
    {
        RestAt(position);
        body.isKinematic = false;
        body.detectCollisions = true;
        hooked = false;
    }

    public void Land(Vector3 position)
    {
        RestAt(position);
        body.detectCollisions = true;
        body.isKinematic = true;
        hooked = false;
        Catch();
        if (grab != null)
            grab.enabled = true;
    }

    public void CarryAt(Vector3 position, Quaternion rotation)
    {
        body.isKinematic = true;
        body.detectCollisions = false;
        body.position = position;
        body.rotation = rotation;
    }

    public void StoreAt(Vector3 position)
    {
        if (grab != null)
            grab.enabled = false;

        RestAt(position);
        body.isKinematic = true;
        body.detectCollisions = false;
        body.rotation = Quaternion.Euler(0f, 90f, 0f);
    }

    private void RestAt(Vector3 position)
    {
        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        body.position = position;
    }


    public void Catch()
    {
        if (caughtState)
            return;
        caughtState = true;
        body.useGravity = true;
        if (catchSound != null)
            AudioSource.PlayClipAtPoint(catchSound, transform.position);
    }

    private void OnDrawGizmosSelected()
    {
        if (Application.isPlaying && points != null)
        {
            Gizmos.color = Color.cyan;
            foreach (Vector3 p in points)
                Gizmos.DrawWireSphere(p, 0.1f);
        }
        if (zone == null)
        {
            Vector3 c = (useStartAsCenter && !Application.isPlaying) ? transform.position : areaCenter;
            Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.3f);
            Gizmos.DrawWireCube(c, areaSize);
        }
    }
}

using System.Collections;
using UnityEngine;

// Victory reward: on Reveal() (wire it to FishDeliveryZone.onAllDelivered) it
// plays an optional portal particle/sound and spawns a reward object (e.g. a
// cake), which rises and scales up out of the portal point.
public class PortalReward : MonoBehaviour
{
    [SerializeField] private GameObject rewardPrefab;     // the cake model/prefab
    [SerializeField] private Transform spawnPoint;        // portal location (defaults to this object)
    [SerializeField] private ParticleSystem portalEffect; // optional flash/portal VFX
    [SerializeField] private AudioClip portalSound;
    [SerializeField] private float riseHeight = 0.6f;
    [SerializeField] private float duration = 1.2f;

    private bool revealed;

    // Wire this to FishDeliveryZone > On All Delivered.
    public void Reveal()
    {
        if (revealed)
            return;
        revealed = true;

        Transform p = spawnPoint != null ? spawnPoint : transform;
        if (portalEffect != null)
            portalEffect.Play();
        if (portalSound != null)
            AudioSource.PlayClipAtPoint(portalSound, p.position);

        if (rewardPrefab != null)
        {
            GameObject reward = Instantiate(rewardPrefab, p.position, p.rotation);
            StartCoroutine(Animate(reward.transform, p.position));
        }
    }

    private IEnumerator Animate(Transform reward, Vector3 basePos)
    {
        Vector3 fullScale = reward.localScale;
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / duration);
            float ease = 1f - Mathf.Pow(1f - k, 3f); // ease-out cubic
            reward.localScale = fullScale * ease;
            reward.position = basePos + Vector3.up * (riseHeight * ease);
            yield return null;
        }
        reward.localScale = fullScale;
        reward.position = basePos + Vector3.up * riseHeight;
    }
}

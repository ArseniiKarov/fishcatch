using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public sealed class FishingRod : MonoBehaviour
{
    public enum Phase { Empty, Ready, Casting, Waiting, Bite, Reeling }

    private const float CastDuration = 0.65f;
    private const float ReelDuration = 2f;

    private FishingLevel level;
    private XRGrabInteractable grab;
    private XRBaseInputInteractor hand;
    private Transform rig;
    private Transform tip;
    private Transform hook;
    private Transform baitOnHook;
    private Transform bobber;
    private Transform reelCrank;
    private LineRenderer line;
    private Vector3 previousTip;
    private Vector3 castStart;
    private Vector3 landing;
    private float sampleAt;
    private float deadline;
    private float reelProgress;
    private bool castLandedInWater;
    private bool reelHeld;
    private bool castArmed;
    private bool needsReturn;
    private Transform desktopGrip;
    private bool hasGestureSample;

    public Phase Current { get; private set; }
    public bool Held => desktopGrip != null || grab.isSelected;
    public Vector3 HookPosition => hook.position;

    public void Initialize(FishingLevel owner, Transform origin, XRGrabInteractable interactable,
        Transform rodTip, Transform hookPoint, Transform attachedBait, Transform floatObject,
        LineRenderer fishingLine, Transform crank)
    {
        level = owner;
        rig = origin;
        grab = interactable;
        tip = rodTip;
        hook = hookPoint;
        baitOnHook = attachedBait;
        bobber = floatObject;
        line = fishingLine;
        reelCrank = crank;
        grab.selectEntered.AddListener(OnGrab);
        grab.selectExited.AddListener(OnRelease);
        grab.activated.AddListener(OnActivate);
        grab.deactivated.AddListener(OnDeactivate);
        SetPhase(Phase.Empty);
    }

    public void AttachBait()
    {
        SetPhase(Phase.Ready);
        Pulse(0.25f, 0.08f);
    }

    public void SetDesktopGrip(Transform grip)
    {
        desktopGrip = grip;
        grab.enabled = false;
        if (grip == null)
        {
            ResetLine();
            level.ReturnRod();
        }
    }

    public void FishDesktop()
    {
        if (desktopGrip == null)
            return;

        switch (Current)
        {
            case Phase.Empty when level.CanUseBaitShortcut:
                AttachBait();
                break;
            case Phase.Ready when level.CanCast:
                Cast(level.AimAtWater(tip.position), 2f);
                break;
            case Phase.Bite:
                Strike(Time.time);
                break;
        }
    }

    public void SetDesktopReel(bool held) => reelHeld = desktopGrip != null && held && Current == Phase.Reeling;

    public void ResetLine()
    {
        reelHeld = false;
        if (Current >= Phase.Casting)
            Miss("Леска смотана. Возьми новую наживку.");
    }

    private void OnGrab(SelectEnterEventArgs args)
    {
        hand = args.interactorObject as XRBaseInputInteractor;
        sampleAt = Time.time + 0.2f;
        castArmed = false;
        hasGestureSample = false;
        needsReturn = false;
    }

    private void OnRelease(SelectExitEventArgs args)
    {
        hand = null;
        reelHeld = false;
        needsReturn = true;
    }

    private void OnActivate(ActivateEventArgs args)
    {
        reelHeld = true;
        if (Current == Phase.Casting && !castLandedInWater)
            RetryCast();
        else if (Current == Phase.Waiting || Current == Phase.Casting)
            Miss("Леска смотана. Возьми новую наживку.");
    }

    private void OnDeactivate(DeactivateEventArgs args) => reelHeld = false;

    private void LateUpdate()
    {
        if (needsReturn && !Held)
        {
            needsReturn = false;
            if (Current >= Phase.Casting)
            {
                level.ReleaseFish();
                SetPhase(Phase.Empty);
            }
            level.ReturnRod();
        }

        if (desktopGrip != null)
            transform.SetPositionAndRotation(desktopGrip.position, desktopGrip.rotation);
        else if (Held)
            ReadGesture();

        UpdateFishing();
        DrawLine();
    }

    private void ReadGesture()
    {
        Vector3 localTip = rig.InverseTransformPoint(tip.position);
        float now = Time.time;
        float elapsed = now - sampleAt;
        if (elapsed < 0f)
            return;
        if (!hasGestureSample)
        {
            previousTip = localTip;
            sampleAt = now;
            hasGestureSample = true;
            return;
        }
        if (elapsed < 0.025f)
            return;

        // Measure the swing relative to the rig so locomotion doesn't cast or strike.
        Vector3 velocity = rig.TransformDirection((localTip - previousTip) / elapsed);
        previousTip = localTip;
        sampleAt = now;
        Vector3 aim = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        float forwardSpeed = Vector3.Dot(velocity, aim);
        switch (Current)
        {
            case Phase.Ready:
                if (forwardSpeed < 0.6f)
                    castArmed = true;
                if (castArmed && forwardSpeed > 1.65f && level.CanCast)
                {
                    castArmed = false;
                    Cast(aim, forwardSpeed);
                }
                break;
            case Phase.Bite:
                if (velocity.y > 0.85f)
                    Strike(now);
                break;
        }
    }

    private void Strike(float now)
    {
        if (now >= deadline)
            return;

        if (!level.HookFish(landing))
        {
            Miss("В этой точке закончилась рыба.");
            return;
        }

        reelProgress = 0f;
        deadline = now + 5f;
        SetPhase(Phase.Reeling);
        Pulse(0.4f, 0.12f);
    }

    private void Cast(Vector3 aim, float speed)
    {
        castLandedInWater = level.TryLandCast(tip.position, aim, speed, out landing);
        castStart = tip.position;
        deadline = Time.time + CastDuration;
        SetPhase(Phase.Casting);
    }

    private void UpdateFishing()
    {
        float now = Time.time;
        switch (Current)
        {
            case Phase.Casting:
                float flight = Mathf.Clamp01(1f - (deadline - now) / CastDuration);
                bobber.position = Vector3.Lerp(castStart, landing, flight) + Vector3.up * (5f * flight * (1f - flight));
                if (flight >= 1f)
                {
                    if (!castLandedInWater)
                    {
                        RetryCast();
                        break;
                    }
                    deadline = now + Random.Range(1.6f, 3f);
                    SetPhase(Phase.Waiting);
                }
                break;
            case Phase.Waiting:
                bobber.position = landing + Vector3.up * (0.03f * Mathf.Sin(now * 5f));
                if (now >= deadline)
                {
                    deadline = now + level.BiteWindow;
                    SetPhase(Phase.Bite);
                    Pulse(0.65f, 0.25f);
                }
                break;
            case Phase.Bite:
                bobber.position = landing + Vector3.down * (0.15f + 0.06f * Mathf.Sin(now * 18f));
                if (now >= deadline)
                    Miss("Поклёвка прошла. Возьми новую наживку.");
                break;
            case Phase.Reeling:
                if (now >= deadline)
                {
                    Miss("Рыба сорвалась. Возьми новую наживку.");
                    break;
                }

                if (reelHeld)
                {
                    reelProgress += Time.deltaTime / ReelDuration;
                    reelCrank.Rotate(Vector3.right, 900f * Time.deltaTime, Space.Self);
                }
                bobber.position = Vector3.Lerp(landing, hook.position, reelProgress);
                level.ReelFish(bobber.position);
                if (reelProgress >= 1f)
                {
                    SetPhase(Phase.Empty);
                    level.LandFish();
                    Pulse(0.5f, 0.18f);
                }
                break;
        }
    }

    private void RetryCast()
    {
        reelHeld = false;
        SetPhase(Phase.Ready);
        level.Hint("Заброс мимо. Направь удочку к кругу и попробуй снова.");
        Pulse(0.18f, 0.12f);
    }

    private void Miss(string message)
    {
        reelHeld = false;
        level.ReleaseFish();
        SetPhase(Phase.Empty);
        level.Hint(message);
        Pulse(0.22f, 0.14f);
    }

    private void SetPhase(Phase phase)
    {
        Current = phase;
        baitOnHook.gameObject.SetActive(phase == Phase.Ready);
        bobber.gameObject.SetActive(phase >= Phase.Casting);
    }

    private void DrawLine()
    {
        Vector3 end = Current >= Phase.Casting ? bobber.position : hook.position;
        Vector3 start = tip.position;
        for (int i = 0; i < line.positionCount; i++)
        {
            float t = (float)i / (line.positionCount - 1);
            line.SetPosition(i, Vector3.Lerp(start, end, t) + Vector3.down * (0.28f * t * (1f - t)));
        }
    }

    private void Pulse(float strength, float seconds)
    {
        if (hand != null)
            hand.SendHapticImpulse(strength, seconds);
    }
}

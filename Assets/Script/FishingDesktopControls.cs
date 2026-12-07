using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Management;

public sealed class FishingDesktopControls : MonoBehaviour
{
    private FishingLevel level;
    private Transform view;
    private CharacterController controller;
    private float pitch;
    private float verticalSpeed;

    public static bool ShouldUseDesktop()
    {
        var manager = XRGeneralSettings.Instance?.Manager;
        var loader = manager?.activeLoader;
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-desktop") >= 0)
        {
            if (loader != null)
            {
                manager.StopSubsystems();
                manager.DeinitializeLoader();
            }

            return true;
        }

        return loader?.GetLoadedSubsystem<XRDisplaySubsystem>()?.running != true;
    }

    public void Initialize(FishingLevel owner, XROrigin origin)
    {
        level = owner;
        controller = origin.GetComponent<CharacterController>();
        foreach (var provider in origin.GetComponentsInChildren<LocomotionProvider>(true))
            provider.enabled = false;

        view = origin.Camera.transform;
        if (view.TryGetComponent(out TrackedPoseDriver tracking))
            tracking.enabled = false;
        view.localPosition = Vector3.zero;
        view.localRotation = Quaternion.identity;
        origin.CameraYOffset = 1.6f;
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        var mouse = Mouse.current;
        if (keyboard == null || mouse == null)
            return;

        if (keyboard.escapeKey.wasPressedThisFrame)
            Cursor.lockState = CursorLockMode.None;
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            level.SetDesktopReel(false);
            if (mouse.leftButton.wasPressedThisFrame && !keyboard.escapeKey.wasPressedThisFrame)
                Cursor.lockState = CursorLockMode.Locked;
            return;
        }

        Vector2 look = mouse.delta.ReadValue() * 0.12f;
        transform.Rotate(0f, look.x, 0f);
        pitch = Mathf.Clamp(pitch - look.y, -85f, 85f);
        view.localRotation = Quaternion.Euler(pitch, 0f, 0f);

        float x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
        float z = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
        Vector3 walk = Vector3.ClampMagnitude(transform.right * x + transform.forward * z, 1f);
        verticalSpeed = controller.isGrounded ? -1f : Mathf.Max(-18f, verticalSpeed - 18f * Time.deltaTime);
        controller.Move((walk * 3.2f + Vector3.up * verticalSpeed) * Time.deltaTime);

        if (keyboard.eKey.wasPressedThisFrame)
            level.InteractDesktop();
        if (keyboard.fKey.wasPressedThisFrame)
            level.FishDesktop();
        if (keyboard.rKey.wasPressedThisFrame)
            level.ResetDesktopLine();
        level.SetDesktopReel(mouse.leftButton.isPressed);
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused)
        {
            Cursor.lockState = CursorLockMode.None;
            if (level != null)
                level.SetDesktopReel(false);
        }
    }

    private void OnDisable()
    {
        Cursor.lockState = CursorLockMode.None;
    }
}

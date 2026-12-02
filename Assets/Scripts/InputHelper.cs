using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public enum GameKey { Enter, R, M, O, Escape, F1, F2, F3, Tab, ZoomIn, ZoomOut, ViewMode }

/// <summary>
/// Reads keyboard / gamepad input. Works with BOTH the new Input System
/// (default in Unity 6 templates) and the old Input Manager, so you never
/// get the "You are trying to read Input using UnityEngine.Input" error.
/// </summary>
public static class InputHelper
{
    /// <summary>+1 = full throttle, -1 = full brake.</summary>
    public static float Throttle()
    {
        float v = 0f;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v -= 1f;
        }
        var gp = Gamepad.current;
        if (gp != null) v += gp.rightTrigger.ReadValue() - gp.leftTrigger.ReadValue();
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) v += 1f;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) v -= 1f;
#endif
        return Mathf.Clamp(v, -1f, 1f);
    }

    /// <summary>-1 = left, +1 = right.</summary>
    public static float Steer()
    {
        float v = 0f;
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) v -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) v += 1f;
        }
        var gp = Gamepad.current;
        if (gp != null)
        {
            float x = gp.leftStick.x.ReadValue();
            if (Mathf.Abs(x) > 0.15f) v += x;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) v -= 1f;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) v += 1f;
#endif
        return Mathf.Clamp(v, -1f, 1f);
    }

    /// <summary>True only on the frame the key was pressed.</summary>
    public static bool Pressed(GameKey key)
    {
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        var gp = Gamepad.current;
        switch (key)
        {
            case GameKey.Enter:
                return (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                    || (gp != null && gp.startButton.wasPressedThisFrame);
            case GameKey.R: return kb != null && kb.rKey.wasPressedThisFrame;
            case GameKey.M: return kb != null && kb.mKey.wasPressedThisFrame;
            case GameKey.O: return kb != null && kb.oKey.wasPressedThisFrame;
            case GameKey.Escape: return kb != null && kb.escapeKey.wasPressedThisFrame;
            case GameKey.F1: return kb != null && kb.f1Key.wasPressedThisFrame;
            case GameKey.F2: return kb != null && kb.f2Key.wasPressedThisFrame;
            case GameKey.F3: return kb != null && kb.f3Key.wasPressedThisFrame;
            case GameKey.Tab: return kb != null && kb.tabKey.wasPressedThisFrame;
            case GameKey.ZoomIn: return kb != null && kb.equalsKey.wasPressedThisFrame;
            case GameKey.ZoomOut: return kb != null && kb.minusKey.wasPressedThisFrame;
            case GameKey.ViewMode: return kb != null && kb.vKey.wasPressedThisFrame;
        }
        return false;
#elif ENABLE_LEGACY_INPUT_MANAGER
        switch (key)
        {
            case GameKey.Enter: return Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            case GameKey.R: return Input.GetKeyDown(KeyCode.R);
            case GameKey.M: return Input.GetKeyDown(KeyCode.M);
            case GameKey.O: return Input.GetKeyDown(KeyCode.O);
            case GameKey.Escape: return Input.GetKeyDown(KeyCode.Escape);
            case GameKey.F1: return Input.GetKeyDown(KeyCode.F1);
            case GameKey.F2: return Input.GetKeyDown(KeyCode.F2);
            case GameKey.F3: return Input.GetKeyDown(KeyCode.F3);
            case GameKey.Tab: return Input.GetKeyDown(KeyCode.Tab);
            case GameKey.ZoomIn: return Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus);
            case GameKey.ZoomOut: return Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus);
            case GameKey.ViewMode: return Input.GetKeyDown(KeyCode.V);
        }
        return false;
#else
        return false;
#endif
    }
}

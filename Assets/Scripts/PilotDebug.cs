using UnityEngine;
using UnityEngine.InputSystem;

public class PilotDebug : MonoBehaviour
{
    private void Update()
    {
        if (Gamepad.current == null) return;

        foreach (var control in Gamepad.current.allControls)
        {
            if (control.IsPressed() && control.displayName != "Left Stick")
            {
                Debug.Log($"[Pilot] Wciœniêto: {control.name} ({control.path})");
            }
        }
    }
}
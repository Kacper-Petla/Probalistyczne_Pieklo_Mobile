using UnityEngine;

public class CalculatorButton : MonoBehaviour, IInteractable
{
    public enum ButtonType
    {
        Digit0 = 0, Digit1 = 1, Digit2 = 2, Digit3 = 3, Digit4 = 4,
        Digit5 = 5, Digit6 = 6, Digit7 = 7, Digit8 = 8, Digit9 = 9,
        Add = 10,       // +
        Subtract = 11,  // -
        Multiply = 12,  // *
        Divide = 13,    // /
        Decimal = 14,   // .
        Clear = 15,     // C
        Equals = 16     // =
    }

    [SerializeField] private CalculatorManager manager;
    [SerializeField] private ButtonType buttonType;

    public void Interact()
    {
        if (manager == null) return;

        switch (buttonType)
        {
            case ButtonType.Add: manager.OnOperatorPressed('+'); break;
            case ButtonType.Subtract: manager.OnOperatorPressed('-'); break;
            case ButtonType.Multiply: manager.OnOperatorPressed('*'); break;
            case ButtonType.Divide: manager.OnOperatorPressed('/'); break;
            case ButtonType.Decimal: manager.OnDecimalPressed(); break;
            case ButtonType.Clear: manager.OnClearPressed(); break;
            case ButtonType.Equals: manager.OnEqualsPressed(); break;
            default: manager.OnDigitPressed((int)buttonType); break;
        }
    }
}
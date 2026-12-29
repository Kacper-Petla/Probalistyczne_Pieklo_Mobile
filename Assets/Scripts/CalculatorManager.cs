using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public class CalculatorManager : NetworkBehaviour
{
    [SerializeField] private TMP_Text screenText;
    [SerializeField] private int maxLength = 18;

    [Header("Audio")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip buttonClickSound;
    [SerializeField] private AudioClip equalsSound;
    [SerializeField] private AudioClip errorSound;

    // Synchronizowany tekst na wyœwietlaczu kalkulatora
    public readonly NetworkVariable<FixedString64Bytes> DisplayText = new(
        "0", NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server
    );

    private bool justCalculated = false;

    public override void OnNetworkSpawn()
    {
        DisplayText.OnValueChanged += (oldVal, newVal) => UpdateScreen(newVal.ToString());
        UpdateScreen(DisplayText.Value.ToString());
    }

    public void OnDigitPressed(int digit)
    {
        if (!IsServer) return;
        PlayAudio(buttonClickSound);

        string current = DisplayText.Value.ToString();

        if (current == "0" || current == "B³¹d" || justCalculated)
        {
            current = digit.ToString();
            justCalculated = false;
        }
        else if (current.Length < maxLength)
        {
            current += digit.ToString();
        }

        DisplayText.Value = current;
    }

    public void OnOperatorPressed(char op)
    {
        if (!IsServer) return;
        PlayAudio(buttonClickSound);

        string current = DisplayText.Value.ToString();
        if (current == "B³¹d")
        {
            current = "0";
        }

        justCalculated = false;

        if (current.Length == 0)
        {
            if (op == '-') current = "-";
            DisplayText.Value = current;
            return;
        }

        char lastChar = current[current.Length - 1];

        // Jeœli ostatni znak to operator, podmieñ go na nowy
        if (IsOperator(lastChar))
        {
            current = current.Substring(0, current.Length - 1) + op;
        }
        else if (current.Length < maxLength)
        {
            current += op;
        }

        DisplayText.Value = current;
    }

    public void OnDecimalPressed()
    {
        if (!IsServer) return;
        PlayAudio(buttonClickSound);

        string current = DisplayText.Value.ToString();
        if (current == "B³¹d" || justCalculated)
        {
            DisplayText.Value = "0.";
            justCalculated = false;
            return;
        }

        // SprawdŸ, czy bie¿¹ca liczba (po ostatnim operatorze) nie ma ju¿ kropki
        int lastOpIndex = current.LastIndexOfAny(new[] { '+', '-', '*', '/' });
        string lastNumber = lastOpIndex >= 0 ? current.Substring(lastOpIndex + 1) : current;

        if (!lastNumber.Contains(".") && current.Length < maxLength)
        {
            if (string.IsNullOrEmpty(lastNumber))
                current += "0.";
            else
                current += ".";

            DisplayText.Value = current;
        }
    }

    public void OnClearPressed()
    {
        if (!IsServer) return;
        PlayAudio(buttonClickSound);

        justCalculated = false;
        DisplayText.Value = "0";
    }

    public void OnEqualsPressed()
    {
        if (!IsServer) return;

        string expr = DisplayText.Value.ToString();
        if (string.IsNullOrEmpty(expr) || expr == "B³¹d") return;

        // Usuñ ewentualny wisz¹cy operator na koñcu (np. "5+")
        while (expr.Length > 0 && IsOperator(expr[expr.Length - 1]))
        {
            expr = expr.Substring(0, expr.Length - 1);
        }

        if (expr.Length == 0) return;

        if (TryEvaluateExpression(expr, out double result))
        {
            // Zaokr¹glij do max 6 miejsc po przecinku, ¿eby unikn¹æ b³êdów typu 0.30000000000000004
            result = Math.Round(result, 6);
            string formatted = result.ToString("G12", CultureInfo.InvariantCulture);

            if (formatted.Length > maxLength)
            {
                formatted = result.ToString("E4", CultureInfo.InvariantCulture);
            }

            DisplayText.Value = formatted;
            justCalculated = true;
            PlayAudio(equalsSound != null ? equalsSound : buttonClickSound);
        }
        else
        {
            DisplayText.Value = "B³¹d";
            justCalculated = true;
            PlayAudio(errorSound);
        }
    }

    private bool TryEvaluateExpression(string expr, out double result)
    {
        result = 0;
        List<double> numbers = new List<double>();
        List<char> operators = new List<char>();

        int i = 0;
        while (i < expr.Length)
        {
            // Obs³uga liczby ujemnej na pocz¹tku wyra¿enia
            bool isNegative = false;
            if (expr[i] == '-' && (i == 0 || IsOperator(expr[i - 1])))
            {
                isNegative = true;
                i++;
            }

            int start = i;
            while (i < expr.Length && (char.IsDigit(expr[i]) || expr[i] == '.'))
            {
                i++;
            }

            if (start == i) return false;

            string numStr = (isNegative ? "-" : "") + expr.Substring(start, i - start);
            if (!double.TryParse(numStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double num))
            {
                return false;
            }
            numbers.Add(num);

            if (i < expr.Length)
            {
                if (!IsOperator(expr[i])) return false;
                operators.Add(expr[i]);
                i++;
            }
        }

        if (numbers.Count == 0 || numbers.Count != operators.Count + 1) return false;

        // Krok 1: Mno¿enie i dzielenie (kolejnoœæ dzia³añ)
        for (int opIdx = 0; opIdx < operators.Count;)
        {
            char op = operators[opIdx];
            if (op == '*' || op == '/')
            {
                double a = numbers[opIdx];
                double b = numbers[opIdx + 1];

                if (op == '/')
                {
                    if (Math.Abs(b) < 1e-12) return false; // dzielenie przez zero
                    numbers[opIdx] = a / b;
                }
                else
                {
                    numbers[opIdx] = a * b;
                }

                numbers.RemoveAt(opIdx + 1);
                operators.RemoveAt(opIdx);
            }
            else
            {
                opIdx++;
            }
        }

        // Krok 2: Dodawanie i odejmowanie
        result = numbers[0];
        for (int opIdx = 0; opIdx < operators.Count; opIdx++)
        {
            if (operators[opIdx] == '+') result += numbers[opIdx + 1];
            else if (operators[opIdx] == '-') result -= numbers[opIdx + 1];
        }

        return !double.IsNaN(result) && !double.IsInfinity(result);
    }

    private bool IsOperator(char c) => c == '+' || c == '-' || c == '*' || c == '/';

    private void UpdateScreen(string text)
    {
        if (screenText != null)
        {
            screenText.text = string.IsNullOrEmpty(text) ? "0" : text;
        }
    }

    private void PlayAudio(AudioClip clip)
    {
        if (audioSource != null && clip != null)
        {
            audioSource.PlayOneShot(clip);
        }
    }
}
using System.Collections;
using Google.XR.Cardboard;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Management;

public class CardboardStarter : MonoBehaviour
{
    [SerializeField] private float startDelay = 0.5f;
    [SerializeField] private bool startInVR = true;

    [Header("UI dla trybu pe³noekranowego")]
    [SerializeField] private GameObject enterVRButtonUI;

    [Header("¯yroskop w trybie pe³noekranowym")]
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private bool enableFlatGyro = true;

    private bool isVRModeActive = false;
    private bool isSwitching = false;

    public bool IsVRModeActive => isVRModeActive;

    private IEnumerator Start()
    {
        Screen.orientation = ScreenOrientation.LandscapeLeft;
        UpdateFlatScreenUI();
        yield return new WaitForSeconds(startDelay);

        if (startInVR)
        {
            yield return SetVRModeCoroutine(true);
        }
        else
        {
            StartFlatGyro();
        }
    }

    private void Update()
    {
        if (isSwitching) return;

        if (isVRModeActive)
        {
            if (Api.IsCloseButtonPressed)
            {
                SetVRMode(false);
            }

            if (Api.IsGearButtonPressed)
            {
                Api.ScanDeviceParams();
            }
        }
        else if (enableFlatGyro && AttitudeSensor.current != null && AttitudeSensor.current.enabled)
        {
            Transform cam = cameraTransform != null ? cameraTransform : (Camera.main != null ? Camera.main.transform : null);
            if (cam != null)
            {
                Quaternion deviceRot = AttitudeSensor.current.attitude.ReadValue();
                Quaternion unityRot = new Quaternion(deviceRot.x, deviceRot.y, -deviceRot.z, -deviceRot.w);
                cam.localRotation = Quaternion.Euler(90f, 0f, 0f) * unityRot;
            }
        }
    }

    private void StartFlatGyro()
    {
        if (!enableFlatGyro) return;
        if (AttitudeSensor.current != null && !AttitudeSensor.current.enabled)
        {
            InputSystem.EnableDevice(AttitudeSensor.current);
        }
    }

    private void StopFlatGyro()
    {
        if (AttitudeSensor.current != null && AttitudeSensor.current.enabled)
        {
            InputSystem.DisableDevice(AttitudeSensor.current);
        }
    }

    public void ToggleVRMode()
    {
        if (isSwitching) return;
        StartCoroutine(SetVRModeCoroutine(!isVRModeActive));
    }

    public void SetVRMode(bool enable)
    {
        if (isSwitching || isVRModeActive == enable) return;
        StartCoroutine(SetVRModeCoroutine(enable));
    }

    private IEnumerator SetVRModeCoroutine(bool enable)
    {
        isSwitching = true;

        if (XRGeneralSettings.Instance == null || XRGeneralSettings.Instance.Manager == null)
        {
            Debug.LogError("[CardboardStarter] Brak XRGeneralSettings lub XRManager!");
            isSwitching = false;
            yield break;
        }

        var xrManager = XRGeneralSettings.Instance.Manager;

        if (enable)
        {
            if (xrManager.activeLoader == null)
            {
                yield return xrManager.InitializeLoader();
            }

            if (xrManager.activeLoader != null)
            {
                StopFlatGyro(); // Wy³¹cz ¿yroskop pe³noekranowy przed startem VR
                Api.ReloadDeviceParams();
                Api.UpdateScreenParams();
                xrManager.StartSubsystems();

                yield return null;
                Api.UpdateScreenParams();
                isVRModeActive = true;
            }
            else
            {
                Debug.LogError("[CardboardStarter] Nie uda³o siê w³¹czyæ trybu VR.");
            }
        }
        else
        {
            if (xrManager.activeLoader != null)
            {
                xrManager.StopSubsystems();
                xrManager.DeinitializeLoader();
            }

            if (Camera.main != null)
            {
                Camera.main.ResetAspect();
                Camera.main.rect = new Rect(0f, 0f, 1f, 1f);
            }

            isVRModeActive = false;
            StartFlatGyro(); // W³¹cz ¿yroskop dla trybu pe³noekranowego
        }

        UpdateFlatScreenUI();
        isSwitching = false;
    }

    private void UpdateFlatScreenUI()
    {
        if (enterVRButtonUI != null)
        {
            enterVRButtonUI.SetActive(!isVRModeActive);
        }
    }

    private void OnDestroy()
    {
        StopFlatGyro();

        if (XRGeneralSettings.Instance != null &&
            XRGeneralSettings.Instance.Manager != null &&
            XRGeneralSettings.Instance.Manager.activeLoader != null)
        {
            XRGeneralSettings.Instance.Manager.StopSubsystems();
            XRGeneralSettings.Instance.Manager.DeinitializeLoader();
        }
    }
}
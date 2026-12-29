using Unity.Netcode;
using UnityEngine;

public class MobileAutoHost : MonoBehaviour
{
    private void Start()
    {
        if (NetworkManager.Singleton != null && !NetworkManager.Singleton.IsListening)
        {
            NetworkManager.Singleton.StartHost();
        }
    }
}
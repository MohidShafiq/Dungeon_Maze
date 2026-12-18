using UnityEngine;

public class CoinPickup : MonoBehaviour
{
    private GameUIManager uiManager;

    void Start()
    {
        uiManager = FindObjectOfType<GameUIManager>();

        if (uiManager == null)
        {
            Debug.LogError("GameUIManager not found!");
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        PlayerStuff player =
            other.GetComponentInParent<PlayerStuff>();

        if (player == null)
            return;

        if (uiManager != null)
        {
            uiManager.AddCoin();
            Destroy(gameObject);
        }
    }
}
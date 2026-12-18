using UnityEngine;

public class FinishLine : MonoBehaviour
{
    public GameUIManager uiManager;

    private void OnTriggerEnter(Collider other)
    {
        PlayerStuff player =
            other.GetComponentInParent<PlayerStuff>();

        if (player == null)
            return;

        if (uiManager != null)
        {
            uiManager.TryFinishGame();
        }
        else
        {
            Debug.LogError("Assign GameUIManager to FinishLine!");
        }
    }
}
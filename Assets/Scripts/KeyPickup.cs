using UnityEngine;

public class KeyPickup : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        KeyInventory inventory =
            other.GetComponentInParent<KeyInventory>();

        if (inventory == null)
            return;

        if (!inventory.hasKey)
        {
            inventory.CollectKey();
            Destroy(gameObject);
        }
    }
}
using UnityEngine;

public class KeyInventory : MonoBehaviour
{
    public bool hasKey = false;

    public void CollectKey()
    {
        hasKey = true;

        Debug.Log("Key collected!");
    }

    public void UseKey()
    {
        hasKey = false;

        Debug.Log("Key used!");
    }
}
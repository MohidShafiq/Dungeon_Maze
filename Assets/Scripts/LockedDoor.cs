
using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;
using System.Collections;

public class LockedDoor : MonoBehaviour
{
    public Transform doorPivot;
    public float openAngle = 90f;
    public float openSpeed = 2f;

    public TMP_Text interactionText;

    private KeyInventory inventory;

    private bool playerNear = false;
    private bool doorOpened = false;
    private bool doorOpening = false;

    private Quaternion closedRotation;
    private Quaternion openedRotation;

    void Start()
    {
        if (doorPivot != null)
        {
            closedRotation = doorPivot.localRotation;
            openedRotation = closedRotation * Quaternion.Euler(0, openAngle, 0);
        }

        if (interactionText != null)
        {
            interactionText.gameObject.SetActive(false);
        }
    }

    void Update()
    {
        if (playerNear == false || doorOpened == true || doorOpening == true)
        {
            return;
        }

        if (inventory == null)
        {
            return;
        }

        if (interactionText != null)
        {
            interactionText.gameObject.SetActive(true);

            if (inventory.hasKey)
            {
                interactionText.text = "Press E to open door";
            }
            else
            {
                interactionText.text = "Door locked - Find the key";
            }
        }

        if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
        {
            if (inventory.hasKey)
            {
                inventory.UseKey();
                StartCoroutine(OpenDoor());
            }
            else
            {
                Debug.Log("You need a key!");
            }
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            inventory = other.GetComponentInParent<KeyInventory>();

            if (inventory != null)
            {
                playerNear = true;
            }
        }
    }

    void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
            playerNear = false;
            inventory = null;

            if (interactionText != null)
            {
                interactionText.gameObject.SetActive(false);
            }
        }
    }

    IEnumerator OpenDoor()
    {
        if (doorPivot == null)
        {
            Debug.Log("Door pivot is missing!");
            yield break;
        }

        doorOpening = true;

        float timer = 0f;

        while (timer < openSpeed)
        {
            timer += Time.deltaTime;

            float amount = timer / openSpeed;

            doorPivot.localRotation = Quaternion.Slerp(
                closedRotation,
                openedRotation,
                amount
            );

            yield return null;
        }

        doorPivot.localRotation = openedRotation;

        doorOpened = true;
        doorOpening = false;

        if (interactionText != null)
        {
            interactionText.gameObject.SetActive(false);
        }

        Debug.Log("Door opened!");
    }
}

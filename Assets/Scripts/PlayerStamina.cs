using UnityEngine;
using UnityEngine.UI;
using StarterAssets;

public class PlayerStamina : MonoBehaviour
{
    [Header("Stamina Settings")]
    public float maxStamina = 100f;
    public float currentStamina = 100f;

    public float staminaDrain = 20f;
    public float staminaRegen = 12f;

    public float staminaNeededToSprint = 25f;

    [Header("UI Settings")]
    public Image staminaImage;

    private ThirdPersonController controller;
    private StarterAssetsInputs input;

    private bool canSprint = true;

    void Start()
    {
        controller = GetComponent<ThirdPersonController>();
        input = GetComponent<StarterAssetsInputs>();
    }

    void Update()
    {
        bool isSprinting = input.sprint &&
                           input.move != Vector2.zero &&
                           canSprint;

        // Drain or regenerate stamina
        if (isSprinting)
        {
            currentStamina -= staminaDrain * Time.deltaTime;
        }
        else
        {
            currentStamina += staminaRegen * Time.deltaTime;
        }

        // Keep stamina within limits
        currentStamina = Mathf.Clamp(currentStamina, 0f, maxStamina);

        // Sprint permission
        if (currentStamina <= 0f)
        {
            canSprint = false;
        }

        if (currentStamina >= staminaNeededToSprint)
        {
            canSprint = true;
        }

        // Update sprint speed
        controller.SprintSpeed = isSprinting && canSprint
            ? 5.335f
            : controller.MoveSpeed;

        // Update stamina UI
        if (staminaImage != null)
        {
            staminaImage.fillAmount = currentStamina / maxStamina;
        }
    }
}
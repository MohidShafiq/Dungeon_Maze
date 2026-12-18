using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class ButtonDiagnostic : MonoBehaviour, IPointerClickHandler
{
    private Button button;

    void Awake()
    {
        button = GetComponent<Button>();

        if (button == null)
        {
            Debug.LogError("ERROR: No Button component found!");
            return;
        }

        button.onClick.AddListener(TestClick);

        Debug.Log("Button Diagnostic Started: " + gameObject.name);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        Debug.Log("POINTER CLICK DETECTED: " + gameObject.name);
    }

    void TestClick()
    {
        Debug.Log("BUTTON ONCLICK WORKING: " + gameObject.name);
    }
}
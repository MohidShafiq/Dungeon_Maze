using UnityEngine;

public class SwingingObject : MonoBehaviour
{
    public float speed = 2f;
    public Vector3 axis;
    public float maxAngle = 45f; 

    private Quaternion startRotation;

    void Start()
    {
        
        startRotation = transform.rotation;
    }

    void Update()
    {
       
        float angle = Mathf.Sin(Time.time * speed) * maxAngle;

        
        transform.rotation = startRotation * Quaternion.Euler(axis*angle);
    }
}
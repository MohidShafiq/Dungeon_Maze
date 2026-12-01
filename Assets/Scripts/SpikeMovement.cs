using UnityEngine;

public class SpikeMovement : MonoBehaviour
{
    public Vector3 axis;

    public float speed;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
   

    // Update is called once per frame
    void Update()
    {
        transform.Translate(axis*speed*Time.deltaTime);
        
    }

    private void OnTriggerEnter()
    {
        Destroy(gameObject);
    }
}

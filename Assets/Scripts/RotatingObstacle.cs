using UnityEngine;

public class RotatingObstacle : MonoBehaviour
{
    public Vector3 vect;
    public float speed;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        //, Space.World
        transform.Rotate(vect*speed*Time.deltaTime, Space.World);
       

        
    }
   
}

using UnityEngine;

public class Movement : MonoBehaviour
{
    public float speed;
    
    public float distance =5;
    Vector3 currentPos;
    Vector3 positionOverTime;
    public Vector3 direction;
    float distMoved;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        currentPos = transform.position;
        //print(pos);
        
    }

    // Update is called once per frame
    void Update()

    {
     distMoved = Vector3.Distance(transform.position, currentPos);
        if (distMoved <= distance)
        {
            transform.Translate(direction * speed * Time.deltaTime, Space.World);

            positionOverTime = transform.position;
            //print(positionOverTime-pos);


        }
        else
        {
            currentPos = positionOverTime;
            direction = -direction;
        }


    }
}

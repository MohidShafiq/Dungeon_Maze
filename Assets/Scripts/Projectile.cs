using UnityEngine;

public class Projectile : MonoBehaviour
{
    public GameObject ArrowGameObject;

    public GameObject ProjectLocation;
   


    private void OnTriggerEnter()
    {
        

       GameObject fire= Instantiate(ArrowGameObject, ProjectLocation.transform.position, ProjectLocation.transform.rotation);
       print("fired");
       Destroy(fire,3f);

    }

   
}

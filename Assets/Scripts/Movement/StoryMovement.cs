using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using UnityEngine;

public class StoryMovement : MonoBehaviour
{
    private const float InputDeadZone = 0.05f;
    public Animator tailAnimator;
    public Animator headAnimator;
    public Transform player;
    public float speed;
    public AIHealth health;
    private float defaultSpeed;
    public float knockbackPower = 10;
    private float knockBackPowerOnBoost;
    private float knockBackDefault;
    public float boostTime;
    public bool boost = false;
    public TrailRenderer boostTrail;
    public Transform collisionEffect;
    public Transform blood;
    public Rigidbody2D rb2d;

    public float boostDuration;



    public static StoryMovement instance = null;

    private void OnCollisionEnter2D(Collision2D other){

       
        if (other.gameObject.tag == "Eatable"){
           // if ((Input.GetAxis("Horizontal") != 0) || (Input.GetAxis("Vertical") != 0)) {
            StartCoroutine(other.gameObject.GetComponent<EatableMovement>().knockBack(knockbackPower, player));
            // Eating pushes the prey away; it must not teleport the player
            // toward a direction derived from the world origin.
            if (health.currentHealth < health.maxHealth)
            {
                health.currentHealth = health.currentHealth + 0.05f;
            }
            //UnityEngine.Debug.Log(headAnimator.GetBool("Bite"));
            // }

        }
        

    }


    void Awake()
    {
        //QualitySettings.vSyncCount = 1;
        //Application.targetFrameRate =-1;
    }

    void Start()
       {
        defaultSpeed = speed;
        boostTrail.emitting = false;
        knockBackPowerOnBoost = knockbackPower * 2;
        knockBackDefault = knockbackPower;
        //rb2d.velocity = new Vector2(2.0f, 2.0f);

    }

    // Update is called once per frame
    

    void Update()
    {
        float horizontal = Input.GetAxis("Horizontal");
        float vertical = Input.GetAxis("Vertical");
        // Ignore input noise and keep the last facing while swimming vertically.
        if (Mathf.Abs(horizontal) <= InputDeadZone) horizontal = 0f;
        if (Mathf.Abs(vertical) <= InputDeadZone) vertical = 0f;
        Vector3 movement = new Vector3(horizontal, vertical, 0f);
    if (horizontal > 0f){
        tailAnimator.SetBool("Side",true);
        headAnimator.SetBool("Side", true);
        }
    else if (horizontal < 0f){
        tailAnimator.SetBool("Side",false);
        headAnimator.SetBool("Side", false);
        }
     // The directional sprite tree has equally weighted left/right clips at
     // x = 0. Bias only its pose, not movement, toward the retained facing.
     float animationHorizontal = horizontal == 0f && vertical != 0f
         ? (headAnimator.GetBool("Side") ? InputDeadZone : -InputDeadZone)
         : horizontal;
     tailAnimator.SetFloat("Horizontal", animationHorizontal);
     tailAnimator.SetFloat("Vertical", movement.y);
     tailAnimator.SetFloat("Magnitude", movement.magnitude);
     headAnimator.SetFloat("Horizontal", animationHorizontal);
     headAnimator.SetFloat("Vertical", movement.y);
     headAnimator.SetFloat("Magnitude", movement.magnitude);


     transform.position = transform.position + movement * (speed * Time.deltaTime);

        if ((Input.GetKeyDown("space") == true) && (boost == false) && (boostTime >= (boostDuration - 8)))
        {
            rb2d.AddForce(movement * 8, ForceMode2D.Impulse);
            boost = true;
            boostTrail.emitting = true;
            boostTime = 0f;
        }



    }

    void FixedUpdate()
    {

        if (boostTime >= 50){
            boostTrail.emitting = false;
        }
        
        if (boost == true)
        {
            speed = speed - 0.5f;

            if (speed <= defaultSpeed)
            {
                boost = false;
                speed = defaultSpeed;
            }

        }
        else
        {
            if (boostTime <= 200){
            boostTime++;
            }
        }
    }


    public IEnumerator knockBackPlayer(float knockbackPower, Transform obj)
    {
     
           
            //trail.emitting = true;

            Vector3 direction = -(obj.transform.position - this.transform.position).normalized;

        //location = (transform.position.x + (direction.x * 100), transform.position.y + (direction.y * 100));
        //speed = defaultSpeed / knockbackPower;
        //health.currentHealth--;
            float angle = (Mathf.Atan2(direction.x, -direction.y) * Mathf.Rad2Deg);
            Instantiate(collisionEffect, transform.position, Quaternion.Euler(0, 0, angle));
            health.currentHealth--;
            rb2d.AddForce(direction * 12, ForceMode2D.Impulse);
        if (health.currentHealth <= 0)
            {
                Instantiate(blood, transform.position, Quaternion.Euler(0, 0, angle));
                Instantiate(collisionEffect, transform.position, Quaternion.Euler(0, 0, angle));

        }

            if (health.currentHealth > 0)
            {
                Instantiate(collisionEffect, transform.position, Quaternion.Euler(0, 0, angle));
        }

       
        

        yield return 0;

    }


}
    

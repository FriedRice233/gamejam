using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using UnityEngine;

public class FindEatable : MonoBehaviour
{
    public Transform player;
    public Animator headAnimator;
    void Update()
    {
        FindClosestEatable();
    }

    void FindClosestEatable()
    {
        if (headAnimator == null)
            return;

        Vector3 origin = player != null ? player.position : transform.position;
        bool canBite = false;
        Eatable[] allEatables = GameObject.FindObjectsOfType<Eatable>();

        foreach (Eatable currentEatable in allEatables)
        {
            if (currentEatable == null)
                continue;
            if ((currentEatable.transform.position - origin).sqrMagnitude <= 1f)
            {
                canBite = true;
                break;
            }
        }
        // This component owns Bite, including the case where no prey remain.
        headAnimator.SetBool("Bite", canBite);
    }
}

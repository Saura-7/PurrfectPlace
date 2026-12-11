using System;
using UnityEngine;
using UnityEngine.AI;

// Put on every item that has been placed in the shop. It remembers where the item was
// and announces when it is picked up or put down, so other scripts can react.
public class Placeable : MonoBehaviour
{
    // "static event": one shared announcement. Anyone can subscribe with Placeable.Lifted += MyMethod;
    public static event Action<Placeable> Lifted;
    public static event Action<Placeable> Placed;
    public static event Action<Placeable> Removed;   // fired when the item is packed back into a box

    public DecorSlot Source { get; set; }              // the catalogue entry it came from (used to repack it later)
    public Vector3 OriginalPosition { get; private set; }
    public Quaternion OriginalRotation { get; private set; }

    // The spot where this item holds a cat (only cages have one)
    public Transform CatHolder
    {
        get
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t.name == "CatHolder") return t;
            return null;
        }
    }    
    
    public void Lift()
    {
        OriginalPosition = transform.position;
        OriginalRotation = transform.rotation;

        NavMeshObstacle obstacle = GetComponent<NavMeshObstacle>();
        if (obstacle != null) obstacle.enabled = false;   // a held item must not block customers

        Lifted?.Invoke(this);   // "?." = only if somebody is subscribed
    }

    public void Drop()
    {
        Placed?.Invoke(this);
    }

    // The item leaves the shop (it became a box again)
    public void Pack()
    {
        Removed?.Invoke(this);
        Destroy(gameObject);
    }    
    
}
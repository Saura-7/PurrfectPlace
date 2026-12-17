using System.Collections.Generic;
using UnityEngine;

// Where bought items arrive, one box per spot.
// A spot is "taken" while a box is its child: picking the box up frees the spot by itself.
public class DropOffZone : MonoBehaviour
{
    public static DropOffZone Instance { get; private set; }

    [SerializeField] private List<Transform> spots = new List<Transform>();   // empty objects on the floor
    [SerializeField] private DecorBox boxPrefab;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private bool IsFree(Transform spot) => spot.childCount == 0;

    public int FreeSpots
    {
        get
        {
            int free = 0;
            foreach (Transform spot in spots) if (IsFree(spot)) free++;
            return free;
        }
    }

    public bool HasRoom(int count) => FreeSpots >= count;

    // Puts one box per item on free spots and returns how many arrived.
    // v0.3 always passes 1; bulk orders later pass more.
    public int Deliver(DecorSlot item, int count)
    {
        int delivered = 0;
        foreach (Transform spot in spots)
        {
            if (delivered == count) break;
            if (!IsFree(spot)) continue;

            DecorBox box = Instantiate(boxPrefab, spot);   // second argument = parent: the spot is now taken
            box.transform.localPosition = Vector3.zero;
            box.transform.localRotation = Quaternion.identity;
            box.Fill(item);
            Juice.PopIn(box.transform, 0.3f);             // same pop as bought items had before
            delivered++;
        }
        return delivered;
    }
}
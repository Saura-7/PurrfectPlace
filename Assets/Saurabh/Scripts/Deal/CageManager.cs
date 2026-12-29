using UnityEngine;
using System.Collections.Generic;

public class CageManager : MonoBehaviour
{
    public static CageManager Instance { get; private set; }
    private readonly string systemName = "CageManager";

    [Header("Store Cages")]
    public List<Transform> allCages; 

    private Dictionary<Transform, BaseCat> occupiedCages = new Dictionary<Transform, BaseCat>();
    // NEW: HashSet to track cages already claimed by an incoming Taker
    private HashSet<Transform> reservedCages = new HashSet<Transform>();
    // Cages the player is holding right now: customers and Givers must not use them
    private HashSet<Transform> liftedCages = new HashSet<Transform>();    

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else Destroy(gameObject);
    }
    
    private void OnEnable()
    {
        Placeable.Lifted += OnLifted;
        Placeable.Placed += OnPlaced;
    }

    private void OnDisable()
    {
        Placeable.Lifted -= OnLifted;
        Placeable.Placed -= OnPlaced;
    }

    private void OnLifted(Placeable p)
    {
        foreach (Transform cage in allCages)
            if (cage != null && cage.IsChildOf(p.transform)) liftedCages.Add(cage);
    }

    // "c => ..." is a tiny inline method: remove every cage that is destroyed or belongs to this item
    private void OnPlaced(Placeable p)
    {
        liftedCages.RemoveWhere(c => c == null || c.IsChildOf(p.transform));
    }

    // A cage is "in use" while it holds a cat or a customer is on the way to it
    public bool IsInUse(Transform cage)
    {
        return occupiedCages.ContainsKey(cage) || reservedCages.Contains(cage);
    }

    // A packed cage leaves the shop
    public void RemoveCage(Transform cage)
    {
        liftedCages.Remove(cage);
        allCages.Remove(cage);
        FreeCage(cage);
    }    

    private void Start()
    {
        // Developer console: "cages" shows how many cages and cats there are
        DevConsole.Add("cages", "cages · how many cages, cats and cats waiting for adoption", args =>
            $"{allCages.Count} cages · {CatCount} cats · {CatsForAdoption} waiting for adoption");
    }

    // Adds a newly bought cage. Called by a DecorSlot that has "Adds Cage" set.
    public void AddCage(Transform cage)
    {
        if (cage == null || allCages.Contains(cage)) return;
        allCages.Add(cage);
        SOALogger.LogState("CageManager", SOALogger.Colors.Cage, "ADD", $"Cage '{cage.name}' added. Total cages: {allCages.Count}");
    }

    // How many cats are in cages and not yet claimed by a Taker (the cats "on display")
    public int CatsForAdoption
    {
        get
        {
            int count = 0;
            foreach (var pair in occupiedCages)
            {
                // On-hold (rare) cats aren't on display for adoption until the player decides
                if (pair.Value != null && !pair.Value.OnHold && !reservedCages.Contains(pair.Key) && !liftedCages.Contains(pair.Key)) count++;
            }
            return count;
        }
    }

    public bool HasEmptyCage()
    {
        return GetAvailableCage() != null;   // a cage in the player's hands doesn't count as free
    }

    // How many cats are in the shop (including one a Taker is carrying to the desk)
    public int CatCount => occupiedCages.Count;

    // Every cat sitting in a cage right now (read-only: callers can look, not change the list)
    public IEnumerable<BaseCat> CatsInCages => occupiedCages.Values;

    // True if at least one cat is in a cage and no Taker has claimed it yet
    public bool HasCatForAdoption()
    {
        return CatsForAdoption > 0;
    }

    // Which cage this cat is in (null if it isn't in one)
    public Transform CageOf(BaseCat cat)
    {
        foreach (var pair in occupiedCages)
        {
            if (pair.Value == cat) return pair.Key;
        }
        return null;
    }

    public Transform GetAvailableCage()
    {
        foreach (Transform cage in allCages)
        {
            if (!occupiedCages.ContainsKey(cage) && !liftedCages.Contains(cage)) return cage;
        }
        return null;
    }

    public void OccupyCage(Transform cage, BaseCat cat)
    {
        if (!occupiedCages.ContainsKey(cage))
        {
            occupiedCages.Add(cage, cat);
            
            cat.MoveTo(cage);   // into the cage at its normal size

            // Debug.Log($"[SOA {systemName}] Cage '{cage.name}' occupied by cat '{cat.name}'. Occupied: {occupiedCages.Count}/{allCages.Count}");
            SOALogger.LogState("CageManager", SOALogger.Colors.Cage, "OCCUPY", $"Cage '{cage.name}' assigned to cat '{cat.name}'. Total Occupied: {occupiedCages.Count}/{allCages.Count}");
        }
    }

    public void FreeCage(Transform cage)
    {
        reservedCages.Remove(cage); // always clear it; safe even if it isn't in the set
        if (occupiedCages.ContainsKey(cage))
        {
            occupiedCages.Remove(cage);
            
            // Debug.Log($"[SOA {systemName}] Cage '{cage.name}' freed. Occupied: {occupiedCages.Count}/{allCages.Count}");
            SOALogger.LogState("CageManager", SOALogger.Colors.Cage, "FREE", $"Cage '{cage.name}' freed. Total Occupied: {occupiedCages.Count}/{allCages.Count}");
        }
    
    }

    // Picks ONE cat at random from every cage no other Taker has claimed, and reserves it.
    // (Taking the first match instead meant some cats were almost never chosen.)
    public KeyValuePair<Transform, BaseCat>? ReserveUnclaimedCatCage()
    {
        // Step 1: make a list of every cat that can be taken right now
        List<KeyValuePair<Transform, BaseCat>> choices = new List<KeyValuePair<Transform, BaseCat>>();

        foreach (var pair in occupiedCages)
        {
            Transform cage = pair.Key;
            BaseCat cat = pair.Value;

            // The cage has a cat, it isn't on hold, claimed, or in the player's hands
            if (cat != null && !cat.OnHold && !reservedCages.Contains(cage) && !liftedCages.Contains(cage))
                choices.Add(pair);
        }

        if (choices.Count == 0) return null;   // no unreserved cats available

        // Step 2: pick one. For whole numbers, Random.Range never returns the top value,
        // so this gives 0 up to Count - 1, which are exactly the positions in the list.
        KeyValuePair<Transform, BaseCat> pick = choices[Random.Range(0, choices.Count)];

        reservedCages.Add(pick.Key);   // reserve at once, so no other Taker can choose it
        SOALogger.LogState("CageManager", SOALogger.Colors.Cage, "RESERVE", $"Cage '{pick.Key.name}' reserved for incoming Taker.");
        return pick;
    }

    // NEW: Unreserves a cage if a Taker leaves or cancels their walk to the cage
    public void UnreserveCage(Transform cage)
    {
        if (cage != null && reservedCages.Contains(cage))
        {
            reservedCages.Remove(cage);
            // Debug.Log($"[SOA {systemName}] Reservation released for cage '{cage.name}'.");
            SOALogger.LogState("CageManager", SOALogger.Colors.Cage, "UNRESERVE", $"Reservation released for cage '{cage.name}'.");
        }
    }

    // Puts a returned cat back into the cage it came from
    public void ReturnCatToCage(Transform cage, BaseCat cat)
    {
        if (cage == null || cat == null || !occupiedCages.ContainsKey(cage)) return;

        occupiedCages[cage] = cat;
        reservedCages.Remove(cage); // the cat is back on the shelf and can be bought again

        cat.MoveTo(cage);
    }

    // ==========================================
    // CARRYING (the player moves a cat by hand)
    // ==========================================

    // The player picks a cat up. The cat stays recorded in its cage, and we RESERVE that cage:
    // Takers skip reserved cages, and Givers can't use it because it still counts as full.
    // "out" parameters are extra return values: fromCage = which cage, refusal = why not.
    public bool TryPickUp(BaseCat cat, out Transform fromCage, out string refusal)
    {
        refusal = "";
        fromCage = CageOf(cat);

        if (fromCage == null) { refusal = "This cat can't be moved."; return false; }   // e.g. a resident
        if (reservedCages.Contains(fromCage)) { refusal = "A customer is coming for this cat."; return false; }

        reservedCages.Add(fromCage);
        SOALogger.LogState("CageManager", SOALogger.Colors.Cage, "CARRY", $"Cat '{cat.name}' picked up from cage '{fromCage.name}'.");
        return true;
    }

    // A cage is OK to put a carried cat in if it is the cage it came from, or it is empty
    public bool CanPlaceIn(Transform fromCage, Transform target)
    {
        return target != null && (target == fromCage || !occupiedCages.ContainsKey(target));
    }

    // Puts the carried cat down. Returns false (and changes nothing) if the cage is taken.
    public bool TryPlace(BaseCat cat, Transform fromCage, Transform target)
    {
        if (!CanPlaceIn(fromCage, target)) return false;

        if (target == fromCage)
        {
            ReturnCatToCage(fromCage, cat);   // back where it came from (also clears the reservation)
            return true;
        }

        FreeCage(fromCage);        // the old cage is empty now (this also clears its reservation)
        OccupyCage(target, cat);   // the new cage takes the cat and moves it in
        return true;
    }

    // The cage nearest to a point in the world, within a radius (null if none is close enough)
    public Transform CageNear(Vector3 point, float radius)
    {
        Transform best = null;
        float bestDistance = radius;
        foreach (Transform cage in allCages)
        {
            float d = Vector3.Distance(cage.position, point);
            if (d < bestDistance) { bestDistance = d; best = cage; }
        }
        return best;
    }
}
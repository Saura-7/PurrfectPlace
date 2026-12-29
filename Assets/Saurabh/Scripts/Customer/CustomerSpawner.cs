using UnityEngine;
using System.Collections;
using System.Collections.Generic;


public class CustomerSpawner : MonoBehaviour
{
    // Every kind of visitor the shop can get. Add new kinds here later (e.g. red-flag adopters).
    public enum CustomerKind { Taker, Giver, Stray, Visitor }

    // One row in the customer pool, edited in the Inspector
    [System.Serializable]
    public class PoolEntry
    {
        public string label = "Customer";       // just a name so the Inspector list is readable
        public CustomerKind kind;
        [Min(0)] public float weight = 1f;       // how often this customer comes (bigger = more often)
        [Min(0)] public float emptyShopBonus;    // extra weight added when the shop has no cats at all
        [Min(0)] public float weightPerCatShown; // extra weight for each cat waiting for adoption (more choice = more adopters)
        public bool needsCatToAdopt;             // only comes if a cat is waiting for adoption
        public bool needsFreeCage;               // early days: only comes if the shop has a free cage
    }

    [Header("Adopter cards (drag the Adopter_ files here)")]
    [SerializeField] private AdopterData[] adopterCards;
    private AdopterData lastCard;   // so the same person doesn't come twice in a row

    public GameObject customerPrefab;
    public Transform spawnPoint;
    [SerializeField] private GameObject landlordPrefab;   // only used at closing time on rent days
    private bool firstSpawnOfDay;
    private bool noFreeCageNow;                      // set before each pick: true if every cage is taken (early days)
    private bool blockStreak;                        // true while the "no three in a row" rule is on
    private CustomerKind lastKind, secondLastKind;   // the last two customers sent
    private int spawnedCount;                        // how many customers so far today

    [Header("Spawn Settings")]
    public float minSpawnTime = 10f;
    public float maxSpawnTime = 25f;

    [Header("Customer Pool")]
    public List<PoolEntry> pool = new List<PoolEntry>
    {
        new PoolEntry { label = "Adopter (Taker)",       kind = CustomerKind.Taker, weight = 0f, weightPerCatShown = 2f, needsCatToAdopt = true },
        new PoolEntry { label = "Owner giving up a cat", kind = CustomerKind.Giver, weight = 4f },
        new PoolEntry { label = "Stray finder (free)",   kind = CustomerKind.Stray, weight = 0.5f, emptyShopBonus = 4f },
    };

    private IEnumerator SpawnRoutine()
    {
        while (true)
        {
            if (CustomerQueueManager.Instance.IsQueueFull())
            {
                yield return null; // Skip spawning until queue opens up
                continue;
            }

            float wait = firstSpawnOfDay ? Random.Range(3f, 6f) : Random.Range(minSpawnTime, maxSpawnTime);
            firstSpawnOfDay = false;
            yield return new WaitForSeconds(wait);

            if (CustomerQueueManager.Instance.IsQueueFull()) continue;

            // 1. Pick who walks in from the pool
            PoolEntry picked = PickFromPool();
            if (picked == null) continue;   // nobody can visit right now, try again next time

            // 2. Spawn them
            SpawnCustomer(picked.kind);
        }
    }

    // Sends one customer of this kind right now. Returns false if the queue is full.
    // Used by the normal spawn loop and by the developer console ("customer giver").
    public bool SpawnCustomer(CustomerKind kind)
    {
        // Visitors never queue, so a full queue doesn't stop them
        if (kind != CustomerKind.Visitor && CustomerQueueManager.Instance.IsQueueFull()) return false;

        // Turn the pool kind into the customer's type
        CustomerAI.CustomerType type = kind == CustomerKind.Taker || kind == CustomerKind.Visitor
            ? CustomerAI.CustomerType.Taker
            : CustomerAI.CustomerType.Giver;   // a Stray finder is a Giver who asks for nothing
        bool isStray = kind == CustomerKind.Stray;

        CoreEconomySystem.Tally($"Arrived · {kind}");

        // Remember the last two kinds, for the "no three in a row" rule
        secondLastKind = lastKind;
        lastKind = kind;
        spawnedCount++;

        // Spawn and initialize
        GameObject newCustomer = Instantiate(customerPrefab, spawnPoint.position, spawnPoint.rotation);
        CustomerAI ai = newCustomer.GetComponent<CustomerAI>();
        if (kind == CustomerKind.Visitor) ai.InitializeVisitor();
        else ai.InitializeCustomer(type, isStray);

        // Only adopters get a customer card
        if (kind == CustomerKind.Taker) ai.SetCard(PickCard());
        return true;
    }

    // Picks a random card whose first day has arrived. Returns null if there is none.
    private AdopterData PickCard()
    {
        int day = DayManager.Instance != null ? DayManager.Instance.Day : 1;

        List<AdopterData> ready = new List<AdopterData>();
        foreach (AdopterData card in adopterCards)
            if (card != null && card.fromDay <= day && card.fromHomes <= HappyHomes.Best) ready.Add(card);

        if (ready.Count > 1) ready.Remove(lastCard);   // not the same one again, if there is a choice
        if (ready.Count == 0) return null;

        lastCard = ready[Random.Range(0, ready.Count)];
        return lastCard;
    }

    // Names of the adopters unlocked when the best score rose from "before" to "after" ("" if none)
    public string NewlyUnlocked(int before, int after)
    {
        List<string> names = new List<string>();
        foreach (AdopterData card in adopterCards)
            if (card != null && card.fromHomes > before && card.fromHomes <= after) names.Add(card.displayName);

        return string.Join(", ", names);
    }

    // DayManager calls this. Returns false if no landlord prefab is set in the Inspector.
    public bool SpawnLandlord()
    {
        if (landlordPrefab == null) return false;

        GameObject landlord = Instantiate(landlordPrefab, spawnPoint.position, spawnPoint.rotation);
        landlord.GetComponent<CustomerAI>().InitializeLandlord();
        return true;
    }

    [Tooltip("The empty-shop stray bonus only applies up to this day (a safety net for new players)")]
    [SerializeField] private int emptyShopBonusUntilDay = 3;

    // Weighted random pick: a row with weight 4 is picked twice as often as a row with weight 2
    private PoolEntry PickFromPool()
    {
        // The empty-shop stray bonus is a safety net for NEW players only (days 1 to 3).
        // Later, a skilled player could empty the cages on purpose to farm free strays.
        int day = DayManager.Instance != null ? DayManager.Instance.Day : 1;
        bool shopEmpty = CageManager.Instance.CatCount == 0 && day <= emptyShopBonusUntilDay;
        int catsShown = CageManager.Instance.CatsForAdoption;

        // Early days: don't send someone who needs a cage when every cage is taken
        noFreeCageNow = day <= emptyShopBonusUntilDay
                        && CageManager.Instance.allCages.Count - CageManager.Instance.CatCount <= 0;

        // First try with the "no three of the same kind in a row" rule on
        blockStreak = true;
        float total = 0f;
        foreach (PoolEntry entry in pool) total += WeightOf(entry, shopEmpty, catsShown);

        // If that left nobody, drop the rule rather than skip the customer
        if (total <= 0f)
        {
            blockStreak = false;
            foreach (PoolEntry entry in pool) total += WeightOf(entry, shopEmpty, catsShown);
        }
        if (total <= 0f) return null;

        // Roll a number between 0 and the total, then walk the list until the roll lands in a row
        float roll = Random.Range(0f, total);
        PoolEntry lastValid = null;

        foreach (PoolEntry entry in pool)
        {
            float w = WeightOf(entry, shopEmpty, catsShown);
            if (w <= 0f) continue;

            lastValid = entry;
            if (roll < w) return entry;
            roll -= w;
        }

        return lastValid;   // only reached because of tiny rounding errors
    }

    [Tooltip("Extra adopter weight per resident cat. A cat on display gives 1.5, so keeping a cat is always worth less than selling it")]
    [SerializeField] private float adopterWeightPerResident = 0.5f;

    // This entry's chance right now (0 = cannot come)
    // Example: a Taker with weight 0 and 2 per cat shown has weight 6 when 3 cats are waiting
    private float WeightOf(PoolEntry entry, bool shopEmpty, int catsShown)
    {
        if (entry.needsCatToAdopt && catsShown == 0) return 0f;
        if (entry.needsFreeCage && noFreeCageNow) return 0f;   // early days, no cage free
        if (entry.kind == CustomerKind.Visitor && catsShown > 0) return 0f;   // only when there's no cat to adopt

        // No third customer of the same kind in a row
        if (blockStreak && spawnedCount >= 2 && lastKind == secondLastKind && entry.kind == lastKind) return 0f;
        // Residents make the shop a little more charming to adopters (only affects rows that come for cats)
        float residentBonus = entry.weightPerCatShown > 0f ? adopterWeightPerResident * ResidentCats.Count : 0f;

        return entry.weight
             + entry.weightPerCatShown * catsShown
             + residentBonus
             + (shopEmpty ? entry.emptyShopBonus : 0f);
    }

    public void StopSpawning()
    {
        StopAllCoroutines();
    }

    public void StartSpawning()
    {
        firstSpawnOfDay = true;
        spawnedCount = 0;   // a new day starts with a clean streak
        StopAllCoroutines();
        StartCoroutine(SpawnRoutine());
    }
}
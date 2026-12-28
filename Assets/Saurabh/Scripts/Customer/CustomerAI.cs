using System.Collections;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.AI;

public class CustomerAI : MonoBehaviour
{
    private readonly string systemName = "CustomerAI";

    public enum CustomerType { Taker, Giver, Landlord }
    public enum CustomerState { Entering, LookingForCat, WalkingToRegister, WaitingAtRegister, Leaving, Browsing }

    public CustomerType myType;
    public CustomerState currentState;

    [Header("References")]
    public Transform handHoldPoint;

    public Transform basketFloor;
    public BaseCat heldCat;

    [Header("Talking")]
    // A collider around the customer's body, so the player can look at them and click.
    // It is only switched ON while they wait at the desk. Walking customers never block your
    // view of a cat, and the player can only "talk" to someone who is ready for a deal.
    [SerializeField] private Collider talkCollider;
    
    private NavMeshAgent agent;
    private Transform exitDoor;
    private Transform targetCage; 
    private bool isAtFrontOfLine = false;
    private bool targetMoving;   // true while the player holds the cage this customer is heading to    

    private Transform doorChimePoint;
    private bool hasChimed;                    // the bell rings once per customer
    private const float doorChimeDistance = 2f;   // metres from the marker (sideways only) to trigger the chime
    
    // How greedy a Giver is: 0.85 = asks 15% less than the cat is worth, 1.35 = asks 35% more.
    // Average 1.1: re-selling a cat WITHOUT caring for it loses a little, so care is where profit comes from.
    [Header("Giver asking price (x the cat's worth)")]
    [SerializeField] private float minAskFactor = 0.85f;
    [SerializeField] private float maxAskFactor = 1.35f;
    public float AskFactor { get; private set; }

    // A Stray finder is a Giver who found a cat outside and asks for nothing
    public bool IsStray { get; private set; }

    public Transform HomeCage => targetCage;

    // The adopter's customer card (stays null for Givers, visitors and the landlord)
    public AdopterData Card { get; private set; }
    private string openingLine;   // chosen once, so they repeat the same line if the deal reopens
    [SerializeField] private Color keywordColor = new Color32(0xC4, 0x56, 0x1C, 0xFF);   // dark tangerine

    [Header("Visitors (when there is no cat to adopt)")]
    [SerializeField] private float lookSeconds = 1.5f;    // looks around before speaking
    [SerializeField] private float afterLineSeconds = 2.5f;   // stays while the bubble is read
    // Said when no cage holds a cat at all (a resident may still be on show)
    [SerializeField] private string[] noCatLines =
    {
        "No cats up for adoption today?",
        "The cages are empty. I'll come back later.",
        "Oh, no one to take home yet.",
    };
    // Said when there are cats in cages, but every one is claimed, on hold or being carried
    [SerializeField] private string[] noneFreeLines =
    {
        "Looks like they're all spoken for.",
        "Someone beat me to it!",
        "None free just now? Next time.",
    };

    [Header("Landlord lines ({0} becomes the rent)")]
    [SerializeField] private string rentLine = "Rent day. That's {0} GP, please.";
    [SerializeField] private string paidLine = "All there. See you tomorrow.";
    [SerializeField] private string shortLine = "Short today? It'll cost more tomorrow.";
    [SerializeField] private string finalLine = "I can't wait any longer. I'm sorry.";

    public string PaidLine => paidLine;
    public string ShortLine => shortLine;
    public string FinalLine => finalLine;

    private Transform browseSpot;   // where visitors stand and look around
    private bool lookingAround;     // makes sure the look-around starts only once

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        if (talkCollider != null) talkCollider.enabled = false;   // nobody is at the desk yet
        agent.avoidancePriority = Random.Range(40, 60);
        
        GameObject exitObj = GameObject.Find("ExitDoorTarget");
        if (exitObj != null) exitDoor = exitObj.transform;
        GameObject doorObj = GameObject.Find("DoorChimePoint");
        if (doorObj != null) doorChimePoint = doorObj.transform;
        GameObject browseObj = GameObject.Find("BrowseSpot");
        if (browseObj != null) browseSpot = browseObj.transform;
        AskFactor = Random.Range(minAskFactor, maxAskFactor);
    }

    // isStray is optional, so old calls like InitializeCustomer(type) still work
    public void InitializeCustomer(CustomerType type, bool isStray = false)
    {
        myType = type;
        IsStray = isStray && type == CustomerType.Giver;
        
        if (myType == CustomerType.Giver)
        {
            if (CustomerQueueManager.Instance.IsQueueFull())
            {
                Debug.LogWarning($"[SOA {systemName}] Queue full. Giver leaving without entering.");
                ChangeState(CustomerState.Leaving);
                return;
            }

            heldCat = CatFactory.Instance.GenerateGiverCat(handHoldPoint);
            heldCat.MoveToHands(handHoldPoint, basketFloor);   // feet on the basket floor

            // A stray was living outside, so it arrives hungry, dirty and without a name
            if (IsStray)
            {
                heldCat.feedingLevel = 0;
                heldCat.cleanlinessLevel = 0;
            }
            else
            {
                heldCat.CatName = NameList.Pick();   // a Giver's cat already has a name
            }
            // Debug.Log($"[SOA {systemName}] Giver initialized with cat '{heldCat.name}'. Joining queue.");
            CustomerQueueManager.Instance.JoinQueue(this);
        }
        else
        {
            if (CustomerQueueManager.Instance.IsQueueFull())
            {
                Debug.LogWarning($"[SOA {systemName}] Queue full. Taker leaving without a cat.");
                ChangeState(CustomerState.Leaving);
                return;
            }
            // Debug.Log($"[SOA {systemName}] Taker initialized. Setting state to Entering.");
            ChangeState(CustomerState.Entering);
        }
    }

    // The spawner calls this for someone who drops in while the shop has no cats.
    // They are still a Taker, they just never pick up a cat or join the queue.
    public void InitializeVisitor()
    {
        myType = CustomerType.Taker;
        ChangeState(CustomerState.Browsing);
    }

    // The spawner calls this at closing time on rent days.
    // The landlord has no cat: he just walks to the desk and waits.
    public void InitializeLandlord()
    {
        myType = CustomerType.Landlord;
        CustomerQueueManager.Instance.JoinQueue(this);
    }

    // The spawner hands each adopter a card
    public void SetCard(AdopterData card)
    {
        Card = card;
        if (card != null && card.openingLines.Length > 0)
            openingLine = Highlight(card.openingLines[Random.Range(0, card.openingLines.Length)], card.keyWords);
    }

    // Wraps every key word in a TextMeshPro colour tag: kids -> <color=#C4561C>kids</color>
    private string Highlight(string line, string[] words)
    {
        string hex = ColorUtility.ToHtmlStringRGB(keywordColor);
        foreach (string word in words)
        {
            if (string.IsNullOrWhiteSpace(word)) continue;   // skip empty entries
            // IgnoreCase finds "shared flat" inside "Shared flat". $0 means "the text that was found", so its capitals stay.
            line = Regex.Replace(line, Regex.Escape(word), "<color=#" + hex + ">$0</color>", RegexOptions.IgnoreCase);
        }
        return line;
    }

    // Shows a line in the bubble over this character's head
    public void Say(string line)
    {
        // "true" also searches switched-off children, and the bubble starts switched off
        SpeechBubble bubble = GetComponentInChildren<SpeechBubble>(true);
        if (bubble != null) bubble.Show(line);
    }

    // string.Format puts the number where {0} is written
    public void SayRent(int due) => Say(string.Format(rentLine, due));

    // Listen for "an item was picked up or put down". Always unsubscribe again, or a destroyed customer keeps being called.
    private void OnEnable()
    {
        Placeable.Lifted += OnItemLifted;
        Placeable.Placed += OnItemPlaced;
    }

    private void OnDisable()
    {
        Placeable.Lifted -= OnItemLifted;
        Placeable.Placed -= OnItemPlaced;
    }

    // Is the moved item the cage (or the thing holding the cage) I am walking to?
    private bool IsMyTarget(Placeable p)
    {
        return currentState == CustomerState.LookingForCat && targetCage != null && targetCage.IsChildOf(p.transform);
    }

    private void OnItemLifted(Placeable p)
    {
        if (!IsMyTarget(p)) return;
        targetMoving = true;
        agent.isStopped = true;   // wait where you are
    }

    private void OnItemPlaced(Placeable p)
    {
        if (!IsMyTarget(p)) return;
        targetMoving = false;
        agent.isStopped = false;
        GoToTargetCage();   // the cage has a new position
    }

    // A placed cage carves a hole in the walkable area, so walk to the nearest walkable point beside it
    private void GoToTargetCage()
    {
        Vector3 spot = targetCage.position;
        if (NavMesh.SamplePosition(spot, out NavMeshHit hit, 3f, NavMesh.AllAreas)) spot = hit.position;
        agent.SetDestination(spot);
    }    
    
    private void Update()
    {
        // Ring the bell once, when a customer walking in gets near the door
        if (!hasChimed && doorChimePoint != null && currentState != CustomerState.Leaving)
        {
            // Compare only left/right and forward/back. Ignore height,
            // because the marker is on the floor and the customer's pivot is higher up.
            Vector3 offset = transform.position - doorChimePoint.position;
            offset.y = 0f;

            if (offset.magnitude <= doorChimeDistance)
            {
                hasChimed = true;
                AudioManager.Play(Sfx.DoorChime);
            }
        }


        // Standing in the queue? Turn to face the right way.
        bool inQueue = currentState == CustomerState.WalkingToRegister || currentState == CustomerState.WaitingAtRegister;
        bool standing = inQueue && !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.1f;
        agent.updateRotation = !standing;   // walking: the agent turns them. Standing: we do.
        if (standing)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, queueFacing, queueTurnSpeed * Time.deltaTime);

        if (currentState == CustomerState.LookingForCat && !targetMoving)
        {
            if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance)
            {
                GrabCatFromCage();
            }
        }
        else if (currentState == CustomerState.WalkingToRegister)
        {
            if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance)
            {
                if (isAtFrontOfLine)
                {
                    // Debug.Log($"[SOA {systemName}] Customer reached register (Spot 0). Waiting for interaction.");
                    ChangeState(CustomerState.WaitingAtRegister);
                }
            }
        }
        else if (currentState == CustomerState.Browsing)
        {
            bool arrived = !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.1f;
            if (arrived && !lookingAround)
            {
                lookingAround = true;
                StartCoroutine(LookAroundThenLeave());
            }
        }
        else if (currentState == CustomerState.Leaving)
        {
            if (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance)
            {
                // Debug.Log($"[SOA {systemName}] Customer reached exit door. Despawning GameObject.");
                Destroy(gameObject);
            }
        }
    }

    public void ChangeState(CustomerState newState)
    {
        // If we change states before reaching the cage (e.g. leaving early), release reservation
        if (currentState == CustomerState.LookingForCat && newState == CustomerState.Leaving && heldCat == null)
        {
            CageManager.Instance.UnreserveCage(targetCage);
        }

        currentState = newState;
        targetMoving = false;
        if (agent != null && agent.isOnNavMesh) agent.isStopped = false;   // isStopped only works on an agent standing on the NavMesh        

        // Clickable only while waiting at the desk (see talkCollider above)
        if (talkCollider != null) talkCollider.enabled = currentState == CustomerState.WaitingAtRegister;
        // Debug.Log($"[SOA {systemName}] {gameObject.name} state changed to: {currentState}");
        SOALogger.LogState("CustomerAI", SOALogger.Colors.Customer, "STATE_CHANGE", $"{gameObject.name} state changed to {currentState}");

        switch (currentState)
        {
            case CustomerState.Entering:
                ChangeState(CustomerState.LookingForCat);
                break;
                
            case CustomerState.LookingForCat:
                FindTargetCatToBuy();
                break;
                
            case CustomerState.Browsing:
                GoBrowsing();
                break;

            case CustomerState.Leaving:
                agent.avoidancePriority = Random.Range(70, 90); // leaving customers give way to everyone else
                if (exitDoor != null) agent.SetDestination(exitDoor.position);
                break;
        }
    }

    private void GoBrowsing()
    {
        if (browseSpot == null)   // no BrowseSpot in the scene: just go home
        {
            ChangeState(CustomerState.Leaving);
            return;
        }

        // A random step around the spot, so two visitors don't stand inside each other
        Vector2 random = Random.insideUnitCircle * 0.6f;
        Vector3 spot = browseSpot.position + new Vector3(random.x, 0f, random.y);
        if (NavMesh.SamplePosition(spot, out NavMeshHit hit, 2f, NavMesh.AllAreas)) spot = hit.position;
        agent.SetDestination(spot);
    }

    private IEnumerator LookAroundThenLeave()
    {
        yield return new WaitForSeconds(lookSeconds);

        SpeechBubble bubble = GetComponentInChildren<SpeechBubble>(true);
        // CatCount is how many cages have a cat. "? :" picks the first list if true, else the second
        string[] lines = CageManager.Instance.CatCount > 0 ? noneFreeLines : noCatLines;

        if (bubble != null && lines.Length > 0)
            bubble.Show(lines[Random.Range(0, lines.Length)]);   // one line at random

        yield return new WaitForSeconds(afterLineSeconds);
        ChangeState(CustomerState.Leaving);
    }

    private Quaternion queueFacing = Quaternion.identity;     // which way to face in the queue
    [SerializeField] private float queueTurnSpeed = 240f;     // degrees per second

    public void MoveToQueueSpot(Vector3 spotPosition, bool isAtRegister, Vector3 lookDirection)
    {
        lookDirection.y = 0f;   // stay upright, never tilt up or down
        if (lookDirection != Vector3.zero) queueFacing = Quaternion.LookRotation(lookDirection);
        currentState = CustomerState.WalkingToRegister;
        isAtFrontOfLine = isAtRegister;
        agent.SetDestination(spotPosition);
        // Debug.Log($"[SOA {systemName}] {gameObject.name} moving to queue spot: {spotPosition}. At register: {isAtRegister}");
    }

    private void FindTargetCatToBuy()
{
    // Ask CageManager for an occupied cage that no other Taker has claimed yet
    var reservedPair = CageManager.Instance.ReserveUnclaimedCatCage();

    if (reservedPair.HasValue)
    {
        targetCage = reservedPair.Value.Key;
        GoToTargetCage();
        // Debug.Log($"[SOA {systemName}] Taker reserved and targeted cat in cage '{targetCage.name}'.");
    }
    else
    {
        // Every cat is already claimed: look around and say so, instead of leaving silently
        ChangeState(CustomerState.Browsing);
    }
}

    private void GrabCatFromCage()
    {
        if (CustomerQueueManager.Instance.IsQueueFull())
        {
            Debug.LogWarning($"[SOA {systemName}] Queue full. Taker leaving without a cat.");
            ChangeState(CustomerState.Leaving);
            return;
        }

        if (targetCage != null)
        {
            BaseCat catInCage = targetCage.GetComponentInChildren<BaseCat>();
            if (catInCage != null)
            {
                heldCat = catInCage;
                heldCat.MoveToHands(handHoldPoint, basketFloor);   // in the basket, feet on its floor

                // Debug.Log($"[SOA {systemName}] Taker picked up cat '{heldCat.name}' from cage '{targetCage.name}'.");

                // CageManager.Instance.FreeCage(targetCage);
                CustomerQueueManager.Instance.JoinQueue(this);
                return;
            }
        }
        
        // Debug.LogWarning($"[SOA {systemName}] Taker reached cage but no cat was present. Leaving store.");
        SOALogger.LogState("CustomerAI", SOALogger.Colors.Customer, "WARNING", $"Taker reached cage but no cat was present. Leaving store.");
        ChangeState(CustomerState.Leaving);
    }

    // ==========================================
    // THE CAT ON THE DESK DURING A DEAL
    // ==========================================

    // The deal opened: the customer sets the cat down on the desk so the player can look at it
    public void PutCatOnDesk(Transform spot)
    {
        if (heldCat == null || spot == null) return;
        PlaceCat(spot, true);   // feet on the desk
        heldCat.OnDesk = true;
        Say(openingLine);   // does nothing if there is no line
    }

    // The customer picks the cat back up (adopted, or a Giver who was turned down)
    public void TakeCatBack()
    {
        if (heldCat == null || !heldCat.OnDesk) return;
        heldCat.OnDesk = false;
        heldCat.MoveToHands(handHoldPoint, basketFloor);   // back in the basket
    }

    // Moves the cat into a new parent and snaps it to that spot
    private void PlaceCat(Transform parent, bool standOnSurface)
    {
        heldCat.MoveTo(parent, standOnSurface);   // MoveTo also keeps the cat its normal size (see BaseCat)
    }

    // True for the second or two while the adopted cat says goodbye on the desk
    public bool IsSayingGoodbye { get; private set; }

    [Header("Adoption goodbye")]
    [SerializeField] private float maxGoodbyeTime = 2f;   // never wait longer than this

    public BaseCat CompleteTakerTransactionAndLeave()
    {
        BaseCat soldCat = heldCat;
        // Debug.Log($"[SOA {systemName}] Taker transaction complete. Leaving with cat '{soldCat?.name}'.");
        StartCoroutine(GoodbyeThenLeave());
        return soldCat;
    }

    // The cat does its goodbye on the desk, THEN the adopter picks it up and leaves
    private IEnumerator GoodbyeThenLeave()
    {
        IsSayingGoodbye = true;
        if (talkCollider != null) talkCollider.enabled = false;   // nothing to click during the goodbye

        if (heldCat != null && heldCat.OnDesk && heldCat.TryGetComponent(out CatReaction reaction))
        {
            float time = reaction.PlayGoodbye();
            AudioManager.Play(Sfx.PurrClean, heldCat.VoicePitch, heldCat.VoiceVolume);
            Juice.Punch(transform, 0.08f);   // the adopter does a happy little bounce
            yield return new WaitForSeconds(Mathf.Min(time, maxGoodbyeTime));
        }

        IsSayingGoodbye = false;
        TakeCatBack();   // the adopter picks the cat up from the desk and leaves with it
        ChangeState(CustomerState.Leaving);
    }

    public BaseCat RejectTakerTransactionAndLeave()
    {
        BaseCat returnedCat = heldCat;
        if (returnedCat != null)
        {
            returnedCat.OnDesk = false;   // the shop keeps it: it goes back to its cage
            returnedCat.transform.SetParent(null);
        }
        heldCat = null;
        // Debug.Log($"[SOA {systemName}] Taker transaction rejected. Leaving empty-handed.");
        ChangeState(CustomerState.Leaving);
        return returnedCat;
    }

    public void RejectGiverOfferAndLeave()
    {
        TakeCatBack();   // the Giver takes their cat back home
        // Debug.Log($"[SOA {systemName}] Giver deal rejected. Leaving store with cat.");
        ChangeState(CustomerState.Leaving);
    }

    public BaseCat AcceptGiverOfferAndLeave()
    {
        BaseCat boughtCat = heldCat;
        if (boughtCat != null)
        {
            boughtCat.OnDesk = false;   // now it's the shop's cat: it goes into a cage
            boughtCat.transform.SetParent(null);
        }
        heldCat = null;
        // Debug.Log($"[SOA {systemName}] Giver deal accepted. Handing over cat '{boughtCat?.name}' and leaving.");
        ChangeState(CustomerState.Leaving);
        return boughtCat;
    }

    public void DismissForNewDay()
    {
        // The day ended in the middle of an adoption goodbye: the cat is already sold,
        // so it leaves with the adopter (never back to a cage)
        if (IsSayingGoodbye)
        {
            StopAllCoroutines();
            IsSayingGoodbye = false;
            TakeCatBack();
            Destroy(gameObject);
            return;
        }

        // A cat left on the desk goes back into the customer's hands first,
        // so it isn't left behind when this customer is removed
        TakeCatBack();

        if (myType == CustomerType.Taker)
        {
            bool waitingWithCat = heldCat != null &&
                (currentState == CustomerState.WalkingToRegister || currentState == CustomerState.WaitingAtRegister);

            if (waitingWithCat)
            {
                // The cat was never sold, so it goes back to its own enclosure
                BaseCat cat = heldCat;
                heldCat = null;
                CageManager.Instance.ReturnCatToCage(HomeCage, cat);
            }
            else if (currentState == CustomerState.LookingForCat)
            {
                // Still walking to the enclosure, so release the reservation
                CageManager.Instance.UnreserveCage(targetCage);
            }
        }

        Destroy(gameObject); 
    }

    private void OnDestroy()
    {
        // If this customer disappears while still walking to a reserved cage, release it
        if (heldCat == null && currentState == CustomerState.LookingForCat && CageManager.Instance != null)
        {
            CageManager.Instance.UnreserveCage(targetCage);
        }
    }
}
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class ReceptionDesk : MonoBehaviour
{
    private readonly string systemName = "ReceptionDesk";

    [Header("Interaction Settings")]
    public float maxInteractionDistance = 10f;

    [Header("Cat on the desk")]
    [SerializeField] private Transform deskCatSpot;   // where the customer puts the cat during a deal

    [Header("UI References")]
    public GameObject dealUIPanel; 
    [SerializeField] private DealScreen dealScreen;   // draws the deal on the monitor (header, big number, buttons)
    [SerializeField] private CashRegister register;

    [Header("Customers present on their own (while you sit at the desk)")]
    [SerializeField] private float presentDelay = 0.6f;   // short pause before the cat lands on the desk
    private float presentTimer;

    [Header("Landlord")]
    [SerializeField] private float unpaidWait = 4f;   // how long he stands at the desk when you can't pay
    private bool landlordWaiting;                     // true during that wait, so he can't be served again

    // True while a deal is on the desk, waiting for your stamp or money
    public bool HasOpenDeal => currentInteractingCustomer != null && dealUIPanel.activeSelf;

    private void Start()     => register.Finished += CompleteDeal;
    private void OnDestroy() => register.Finished -= CompleteDeal;    

    private InputSystem_Actions inputActions;
    private InputAction CompleteDealAction;

    private CustomerAI currentInteractingCustomer;
    private int currentDealPrice;
    private int currentGift;    // a surprise bonus that arrives tomorrow, if the match goes well
    [SerializeField, Range(0f, 1f)] private float giftBonus = 0.4f;   // 0.4 = the gift is an extra 40% of the price

    // Care tiers moved to CareRules (one place for every care number)
    [SerializeField] private TipData rareCatTip;             // shown the first time a rare cat lands on the desk
    // One desk in the shop, so other scripts (like CustomerPatience) can reach it
    public static ReceptionDesk Instance { get; private set; }
    
    
    private void Awake()
    {
        Instance = this;
    }

    private void OnEnable()
    {
        inputActions = new InputSystem_Actions();
        CompleteDealAction = inputActions.Player.CompleteDeal;
        inputActions.Player.Enable();
    }

    private void OnDisable()
    {
        if (inputActions != null) inputActions.Player.Disable();
    }

    private void Update()
    {
        // The Interact action is bound to E and the left mouse button (and the gamepad trigger),
        // so one check covers every way the player can interact.
        if (CompleteDealAction.WasPressedThisFrame())
        {
            OnInteractPressed();
        }

        PresentWaitingCustomer();
    }

    // Seated, nothing on the desk and someone waiting? Then their deal opens by itself.
    private void PresentWaitingCustomer()
    {
        CustomerAI waiting = CustomerQueueManager.Instance.GetCurrentCustomerAtDesk();

        bool ready = DealMode.IsOpen && !HasOpenDeal && !landlordWaiting && waiting != null && !waiting.IsSayingGoodbye;
        if (!ready)
        {
            presentTimer = 0f;   // start the pause again next time
            return;
        }

        // Time.deltaTime is 0 while paused, so nothing opens behind the pause menu
        presentTimer += Time.deltaTime;
        if (presentTimer < presentDelay) return;

        presentTimer = 0f;
        ProcessTransaction();
    }

    private void OnInteractPressed()
    {
        if (Camera.main == null) return;

        // While a menu or the day summary is open the cursor is free.
        // Ignore input then, so clicking a menu button can't also press something in the world behind it.
        if (Cursor.lockState != CursorLockMode.Locked) return;

        Ray ray = Camera.main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));

        if (Physics.Raycast(ray, out RaycastHit hit, maxInteractionDistance))
        {
            // 0. The shop PC: sit down at it (its Buy buttons are then clicked with the mouse)
            ShopComputer computer = hit.collider.GetComponentInParent<ShopComputer>();
            if (computer != null)
            {
                computer.SitDown();
                return;
            }

            // A stamp or the register, clicked while standing up: sit down first.
            // The click only takes the seat, so nothing gets stamped by accident.
            if (!DealMode.IsOpen && IsDeskControl(hit.collider))
            {
                ProcessTransaction();
                return;
            }

            // 1. A world-space button (stamps, money slots, the drawer, the sign)
            WorldSpaceUIButton uiButton = hit.collider.GetComponent<WorldSpaceUIButton>();
            if (uiButton != null)
            {
                uiButton.PressButton();
                return;
            }

            // 2. A customer: talking to the one at the front of the line starts the deal.
            //    GetComponentInParent also finds the customer when you click the cat they're holding.
            CustomerAI customer = hit.collider.GetComponentInParent<CustomerAI>();
            if (customer != null)
            {
                if (customer == CustomerQueueManager.Instance.GetCurrentCustomerAtDesk()) ProcessTransaction();
                return;   // someone further back in the line: nothing happens yet
            }

            // 3. The desk itself still works too: serve the customer
            if (hit.collider.gameObject == gameObject || hit.collider.GetComponentInParent<ReceptionDesk>() != null)
            {
                ProcessTransaction();
            }
        }
    }

    // True if this collider is one of the stamps, or any part of the cash register
    public static bool IsDeskControl(Collider hit)
    {
        return hit.GetComponentInParent<DealStamp>() != null || hit.GetComponentInParent<CashRegister>() != null;
    }

    private void ProcessTransaction()
    {
        // You must stand at the desk spot to serve. Already in deal mode? Then you're in place.
        if (DealMode.Instance != null && !DealMode.IsOpen && !DealMode.Instance.PlayerInPlace())
        {
            MessageUI.Notify("Stand behind the desk to serve customers", ToastKind.Bad);
            return;
        }
        currentInteractingCustomer = CustomerQueueManager.Instance.GetCurrentCustomerAtDesk();
        // Nobody to serve (empty desk, or they're just saying goodbye): sit down anyway
        if (currentInteractingCustomer == null || currentInteractingCustomer.IsSayingGoodbye)
        {
            currentInteractingCustomer = null;
            if (DealMode.Instance != null) DealMode.Instance.Enter();
            return;
        }

        // The landlord has no cat, so his "deal" is handled on its own
        if (currentInteractingCustomer.myType == CustomerAI.CustomerType.Landlord)
        {
            PresentRent();
            return;
        }

        bool panelWasOpen = dealUIPanel.activeSelf;   // clicking again shouldn't replay the animation

        if (currentInteractingCustomer != null && currentInteractingCustomer.heldCat != null)
        {
            BaseCat cat = currentInteractingCustomer.heldCat;

            // Turn the panel on FIRST, so its text objects are active when we fill them in
            dealUIPanel.SetActive(true);

            if (currentInteractingCustomer.myType == CustomerAI.CustomerType.Taker)
            {
                int catPrice = cat.CalculateFinalPrice();
                int starBonus = CareRules.StarBonus(cat);       // 0 if she isn't a star
                currentDealPrice = catPrice + starBonus;        // paid in full at the desk
                AdopterData card = currentInteractingCustomer.Card;

                // The gift is extra money, and a secret until the morning news. A red flag never sends one.
                bool givesGift = card != null && card.kind != AdopterKind.RedFlag;
                currentGift = givesGift ? Mathf.RoundToInt(catPrice * giftBonus) : 0;   // from her own price, without the star bonus

                dealScreen.ShowAdoption(cat, currentDealPrice, card, starBonus);
            }
            else if (currentInteractingCustomer.myType == CustomerAI.CustomerType.Giver)
            {
                // What the player has, so the screen can warn BEFORE they press Buy
                int gp = CoreEconomySystem.Instance.GetGP(systemName);
                int freeCages = CageManager.Instance.allCages.Count - CageManager.Instance.CatCount;

                if (currentInteractingCustomer.IsStray)
                {
                    // A stray finder asks for nothing
                    currentDealPrice = 0;
                    dealScreen.ShowStray(cat, gp, freeCages);
                }
                else
                {
                    // What the cat is really worth, and what this Giver asks for it
                    int catValue = cat.CalculateFinalPrice();
                    currentDealPrice = Mathf.Max(10, Mathf.RoundToInt(catValue * currentInteractingCustomer.AskFactor));
                    dealScreen.ShowPurchase(cat, currentDealPrice, catValue, gp, freeCages);
                }
            }

            // Both kinds of customer set the cat down on the desk while you decide
            currentInteractingCustomer.PutCatOnDesk(deskCatSpot);
            
            if (DealMode.Instance != null) DealMode.Instance.Enter();
            
            if (!panelWasOpen)
            {
                Juice.PopIn(dealUIPanel.transform, 0.25f);                    // the deal screen pops open
                Juice.Squash(currentInteractingCustomer.heldCat.transform);   // the cat lands softly on the desk
                if (cat.IsRare)
                {
                    AudioManager.Play(Sfx.RareCat);                           // something special just arrived
                    TipCard.Show(rareCatTip);                                // explained once, the first time
                }
            }
        }
        else
        {
            Debug.LogWarning($"[SOA {systemName}] Interaction attempt failed: No valid customer standing at front of register line.");
        }
    }

    // The landlord at the desk: ask for the rent and open the register
    private void PresentRent()
    {
        if (landlordWaiting) return;   // he has already had his answer

        CustomerAI landlord = currentInteractingCustomer;
        if (DealMode.Instance != null) DealMode.Instance.Enter();
        if (register.IsWaiting) return;   // already counting: don't empty the pile

        int due = DayManager.Instance.RentDueToday;
        int gp = CoreEconomySystem.Instance.GetGP(systemName);

        // Not enough money: nothing to count. He says so, waits a moment, then leaves.
        if (gp < due)
        {
            bool shopCloses = DayManager.Instance.SettleRentNow();
            landlord.Say(shopCloses ? landlord.FinalLine : landlord.ShortLine);
            MessageUI.Notify($"Rent not paid: you have {gp} of {due} GP", ToastKind.Bad);
            AudioManager.Play(Sfx.PoliteNo);
            StartCoroutine(LandlordWaitsThenLeaves());
            return;
        }

        currentDealPrice = due;
        dealUIPanel.SetActive(true);
        dealScreen.ShowRent(due, gp);
        Juice.PopIn(dealUIPanel.transform, 0.25f);
        landlord.SayRent(due);

        // Same as paying a Giver: nothing handed to us, the whole amount is owed
        register.BeginPayment(due, 0, due, true);
    }

    // A coroutine can pause in the middle (yield) while the rest of the game keeps running
    private IEnumerator LandlordWaitsThenLeaves()
    {
        landlordWaiting = true;
        yield return new WaitForSeconds(unpaidWait);
        landlordWaiting = false;

        // He may already be gone, for example if the day was ended during the wait
        if (currentInteractingCustomer != null &&
            currentInteractingCustomer.myType == CustomerAI.CustomerType.Landlord)
            SendLandlordHome();
    }

    // Closes the rent screen and sends him out of the door
    private void SendLandlordHome()
    {
        CustomerAI landlord = currentInteractingCustomer;
        currentInteractingCustomer = null;
        dealUIPanel.SetActive(false);
        CustomerQueueManager.Instance.AdvanceQueue();
        landlord.ChangeState(CustomerAI.CustomerState.Leaving);
    }

    // Why Approve can't work right now, or "" when it can. The stamp goes grey while there is a reason.
    public string AcceptBlockReason
    {
        get
        {
            // Only buying or taking in a cat can be blocked: it needs a cage and, maybe, money
            if (!HasOpenDeal || register.IsWaiting) return "";
            if (currentInteractingCustomer.myType != CustomerAI.CustomerType.Giver) return "";

            if (CageManager.Instance.GetAvailableCage() == null) return "No free cage";

            bool tooPoor = currentDealPrice > 0 && CoreEconomySystem.Instance.GetGP(systemName) < currentDealPrice;
            return tooPoor ? "Not enough GP" : "";
        }
    }

    // The green stamp calls this. It decides whether the deal can happen and who pays what.
    public void AcceptDeal()
    {
        if (currentInteractingCustomer == null || register.IsWaiting) return;

        if (currentInteractingCustomer.myType == CustomerAI.CustomerType.Taker)
        {
            int paid = PickPayment(currentDealPrice);
            // Exact money still opens the drawer: change due is 0, so the player just closes it
            register.BeginPayment(currentDealPrice, paid, paid - currentDealPrice);
            return;
        }

        // Safety net: the grey stamp already refuses to fire. The deal stays open either way.
        if (AcceptBlockReason != "") return;

        // A Giver hands over nothing (paid = 0) and is owed the whole price.
        // A free stray has a price of 0, so there is nothing to count.
        register.BeginPayment(currentDealPrice, 0, currentDealPrice);
    }

    // What a Taker hands over: exact, or rounded up to the next 10, 50 or 100
    [SerializeField, Range(0f, 1f)] private float exactPayChance = 0.15f;   // how often they pay exactly
    [SerializeField, Range(0f, 1f)] private float looseCoinChance = 0.4f;   // how often coins come on top    

    // What a Taker hands over: usually more than the price, so there is change to count
    private int PickPayment(int price)
    {
        if (Random.value < exactPayChance) return price;   // Random.value is 0 to 1

        int[] notes = { 10, 50, 100 };
        int note = notes[Random.Range(0, notes.Length)];
        int paid = (price / note + 1) * note;              // the next multiple of the note ABOVE the price
        if (Random.value < looseCoinChance) paid += Random.Range(1, 5);   // adds 1 to 4 (5 is not included)
        return paid;
    }

    // The money is settled. 'extra' is what the player gave beyond what was owed.
    private void CompleteDeal(int extra)
    {
        if (currentInteractingCustomer == null) return;

        // Rent counted out: take it and send him home
        if (currentInteractingCustomer.myType == CustomerAI.CustomerType.Landlord)
        {
            DayManager.Instance.SettleRentNow();
            if (extra > 0) CoreEconomySystem.Instance.ModifyGP(-extra, "Register");   // overpaid by mistake
            AudioManager.Play(Sfx.CoinsOut);
            MessageUI.Notify($"Rent paid: {currentDealPrice} GP", ToastKind.Good);
            currentInteractingCustomer.Say(currentInteractingCustomer.PaidLine);
            SendLandlordHome();
            return;
        }

        if (currentInteractingCustomer.myType == CustomerAI.CustomerType.Taker)
        {
            // Read the cat's care BEFORE the Taker leaves with it
            BaseCat adoptedCat = currentInteractingCustomer.heldCat;
            int care = adoptedCat != null ? adoptedCat.feedingLevel + adoptedCat.cleanlinessLevel : 0;
            CatBehavior personality = adoptedCat != null ? adoptedCat.Behavior : CatBehavior.Playful;
            string who = adoptedCat != null ? adoptedCat.DisplayName : "The cat";   // a former resident uses its name
            if (adoptedCat != null && adoptedCat.IsStar) CoreEconomySystem.Tally("Star bonuses (GP)", CareRules.StarBonus(adoptedCat));
            AdoptionLedger.Record(adoptedCat, currentInteractingCustomer.Card, currentGift, DayManager.Instance != null ? DayManager.Instance.Day : 99);   // for tomorrow's news

            // Mood reward. TryGetComponent is false if this customer has no patience script.
            int tip = 0;
            string mood = "";
            if (currentInteractingCustomer.TryGetComponent(out CustomerPatience patience))
            {
                tip = patience.Tip;
                mood = patience.MoodLine;
            }

            CoreEconomySystem.Instance.ModifyGP(currentDealPrice + tip - extra, systemName);
            if (tip > 0) CoreEconomySystem.Tally("Tips (GP)", tip);
            CoreEconomySystem.Tally($"Adopted · {CareRules.Name(CareRules.TierOf(care))}");
            CoreEconomySystem.Tally("Adoption fees (GP)", currentDealPrice);
            AudioManager.Play(Sfx.CoinsIn);
            DayManager.RecordCatSold();
            currentInteractingCustomer.CompleteTakerTransactionAndLeave();
            CageManager.Instance.FreeCage(currentInteractingCustomer.HomeCage); // the cat is adopted, so the cage is free now

            // No "Adopted! +75 GP" toast: the deal screen showed the number and the GP counter rolls it.
            // Saying it a third time made each signal matter less (design flaw 9). Only the heart toast stays.

            // One heart toast in the cat's own voice; the best-cared cats get a little praise in front
            CareTier tier = CareRules.TierOf(care);
            string praise = tier == CareTier.Purrfect ? "A purrfect adoption! "
                          : tier == CareTier.WellCared ? "A happy adoption! "
                          : "";
            string message = praise + GoodbyeLine(personality, who);
            if (tip > 0) message += $"  +{tip} GP tip";
            // The customer says their mood line themselves, in a bubble over their head
            // "true" also searches switched-off children, and the bubble starts switched off
            SpeechBubble bubble = currentInteractingCustomer.GetComponentInChildren<SpeechBubble>(true);
            if (bubble != null) bubble.Show(mood);
            MessageUI.Notify(message, ToastKind.Heart);
        }
        else if (currentInteractingCustomer.myType == CustomerAI.CustomerType.Giver)
        {
            int playerMoney = CoreEconomySystem.Instance.GetGP(systemName);
            Transform emptyCage = CageManager.Instance.GetAvailableCage();

            // A free stray can always be taken in, even if GP is negative
            bool canAfford = currentDealPrice == 0 || playerMoney >= currentDealPrice;

            if (canAfford && emptyCage != null)
            {
                // What actually left the drawer: the price, plus anything handed over by mistake
                int paidOut = currentDealPrice + extra;
                if (paidOut > 0)
                {
                    CoreEconomySystem.Instance.ModifyGP(-paidOut, systemName);
                    AudioManager.Play(Sfx.CoinsOut);
                }
                DayManager.RecordCatBought();
                CoreEconomySystem.Tally(currentDealPrice > 0 ? "Bought from a Giver" : "Stray taken in");
                if (currentDealPrice > 0) CoreEconomySystem.Tally("Paid to Givers (GP)", currentDealPrice);
                BaseCat boughtCat = currentInteractingCustomer.AcceptGiverOfferAndLeave();
                CageManager.Instance.OccupyCage(emptyCage, boughtCat);
                if (currentInteractingCustomer.IsStray) StartCoroutine(OfferName(boughtCat));

                MessageUI.Notify(currentDealPrice > 0 ? $"Deal accepted: -{currentDealPrice} GP" : "Stray taken in!", ToastKind.Good);
            }
            else
            {
                MessageUI.Notify(emptyCage == null ? "No free cage!" : "Not enough GP!", ToastKind.Bad);
                HandleReject(true);
                return;
            }
        }

        TutorialNote.Complete(TutorialStep.Serve);

        dealUIPanel.SetActive(false);

        // An adopter says goodbye at the desk first: the next customer waits until that's over,
        // so they don't walk into the cat's goodbye. Everyone else moves the line on at once.
        if (currentInteractingCustomer.IsSayingGoodbye)
            StartCoroutine(AdvanceAfterGoodbye(currentInteractingCustomer));
        else
            CustomerQueueManager.Instance.AdvanceQueue();

        currentInteractingCustomer = null;
    }

    // A stray has no name yet. Wait a moment so the player sees it arrive, then offer one.
    private System.Collections.IEnumerator OfferName(BaseCat cat)
    {
        yield return new WaitForSeconds(0.6f);
        if (cat != null) RareCatPanel.Open(cat);
    }

    // Waits until the adopter has finished saying goodbye, then lets the next customer step up
    private System.Collections.IEnumerator AdvanceAfterGoodbye(CustomerAI adopter)
    {
        while (adopter != null && adopter.IsSayingGoodbye) yield return null;   // check again every frame

        // Only if they're still first in line (the day may have ended and cleared the queue meanwhile)
        if (CustomerQueueManager.Instance.Front == adopter) CustomerQueueManager.Instance.AdvanceQueue();
    }

    // How each personality leaves the shop
    // who = the cat's name, or "The lazy one" etc. for unnamed cats
    private static string GoodbyeLine(CatBehavior personality, string who)
    {
        switch (personality)
        {
            case CatBehavior.Lazy:     return $"{who} barely woke up to leave.";
            case CatBehavior.Skittish: return $"{who} peeked back once, then left happy.";
            case CatBehavior.Angry:    return $"{who} pretended not to care. It cared.";
            default:                   return $"{who} bounced off with its new family!";
        }
    }

    // The Reject button on the deal monitor calls this. The player chose to say no.
    public void RejectDeal()
    {
        if (register.IsWaiting) return;   // already approved        
        HandleReject(false);
    }

    // The shared rejection logic. forcedByGame is true when the game rejects the deal for the player.
    private void HandleReject(bool forcedByGame)
    {
        if (currentInteractingCustomer == null) return;
        register.Clear();        
        CoreEconomySystem.Tally(forcedByGame ? "Refused · couldn't" : "Refused · chose to");

        if (currentInteractingCustomer.myType == CustomerAI.CustomerType.Taker)
        {
            BaseCat returnedCat = currentInteractingCustomer.RejectTakerTransactionAndLeave();

            if (returnedCat != null)
            {
                CageManager.Instance.ReturnCatToCage(currentInteractingCustomer.HomeCage, returnedCat);
            }
        }
        else if (currentInteractingCustomer.myType == CustomerAI.CustomerType.Giver)
        {
            currentInteractingCustomer.RejectGiverOfferAndLeave();
        }

        if (forcedByGame)
        {
            DayManager.RecordMissed();      // counted as "missed" in the day summary
            MessageUI.Notify("Deal missed", ToastKind.Bad);
        }
        else
        {
            DayManager.RecordDeclined();    // counted as "declined" in the day summary
            MessageUI.Notify("Deal declined");   // saying no costs nothing
        }
    
        AudioManager.Play(Sfx.PoliteNo);
        TutorialNote.Complete(TutorialStep.Serve);

        dealUIPanel.SetActive(false);
        CustomerQueueManager.Instance.AdvanceQueue();
        currentInteractingCustomer = null;
    }

    public void CancelCurrentDeal()
    {
        register.Clear();        
        if (currentInteractingCustomer != null) currentInteractingCustomer.TakeCatBack();
        currentInteractingCustomer = null;
        if (dealUIPanel != null) dealUIPanel.SetActive(false);
        if (DealMode.Instance != null) DealMode.Instance.Exit();
    }
}
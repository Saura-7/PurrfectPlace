using UnityEngine;
using TMPro;

public class InteractionPromptUI : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private TextMeshProUGUI promptText;
    [SerializeField] private GameObject promptCard;   // the dark card behind the prompt (hidden when there's no prompt)
    [SerializeField] private CatInfoTag infoTag;   // the floating tag above cats (optional)

    [Header("Distances")]
    [SerializeField] private float catDistance = 5f;
    [SerializeField] private float deskDistance = 10f;

    private string lastText = "";
    private BaseCat lookedAtCat;   // the cat under the crosshair this frame (null if none)

    private void Update()
    {
        string newText = GetPromptText();

        // Only touch the UI when the text actually changes
        if (newText != lastText)
        {
            lastText = newText;
            // The panel lists one control per line: every wide gap between actions becomes a new line
            promptText.text = newText.Replace(Gap, "\n");

            // No prompt = no empty dark box floating in the middle of the screen
            if (promptCard != null) promptCard.SetActive(newText != "");
        }

        // Show the floating tag on the cat we look at, hide it otherwise
        if (infoTag != null)
        {
            if (lookedAtCat != null) infoTag.Show(lookedAtCat);
            else infoTag.Hide();
        }
    }

    // Unity calls OnDisable automatically when this script is switched off (for example when the game freezes)
    private void OnDisable()
    {
        lastText = "";
        lookedAtCat = null;

        // Wipe the text so an old prompt doesn't stay on screen over the pause menu or summary
        if (promptText != null) promptText.text = "";
        if (promptCard != null) promptCard.SetActive(false);
        if (infoTag != null) infoTag.Hide();
    }

    private string GetPromptText()
    {
        lookedAtCat = null;   // start each frame with "not looking at a cat"

        // Hands full: the only useful thing to say is where the cat can go
        if (PlayerCarry.Instance != null && PlayerCarry.Instance.IsCarrying)
            return PlayerCarry.Instance.CarryPrompt();
        
        // Move mode (V) or holding a placed item: the placer says what the keys do
        if (DecorPlacer.Instance != null && (DecorPlacer.Instance.MoveModeOn || DecorPlacer.Instance.IsMoving))
            return DecorPlacer.Instance.MovePrompt();        

        Camera cam = Camera.main;
        if (cam == null) return "";

        Ray ray = new Ray(cam.transform.position, cam.transform.forward);
        float maxDistance = Mathf.Max(catDistance, deskDistance);

        if (!Physics.Raycast(ray, out RaycastHit hit, maxDistance)) return "";

        // 1. Looking at a cat
        BaseCat cat = hit.collider.GetComponent<BaseCat>();

        // A cat on the desk in a deal: show its tag so you can inspect it, but no care prompt
        if (cat != null && cat.OnDesk && hit.distance <= deskDistance)
        {
            lookedAtCat = cat;
            return "Stamp Approve or Decline";
        }
        if (cat != null && hit.distance <= catDistance && !cat.IsHeldByCustomer)
        {
            lookedAtCat = cat;   // the floating tag shows this cat's traits and worth

            // One short row: only what you can DO. Who the cat is lives on the tag above it.
            // A resident needs no care, so Feed and Clean are only offered for other cats
            // (and in the evening to nobody: no money in the evening)
            string care = cat.IsResident || PlaytimeManager.IsEvening ? "" : CareText(cat, true) + Gap + CareText(cat, false) + Gap;
            string play = PlaytimeManager.CanPlayWith(cat) ? $"{Key(PromptAction.Play)} Play with her" + Gap : "";
            string prompt = play + care + $"{Key(PromptAction.Pet)} Pet";

            // A rare cat on hold, or a resident, has a choice to make. A nameless cat can be named.
            if (cat.IsRare && (cat.OnHold || cat.IsResident))
                prompt += Gap + $"{Key(PromptAction.CatOptions)} Options";
            else if (string.IsNullOrEmpty(cat.CatName))
                prompt += Gap + $"{Key(PromptAction.CatOptions)} Name";

            // Only cats sitting in a cage can be carried (residents can't yet)
            if (CageManager.Instance != null && CageManager.Instance.CageOf(cat) != null)
                prompt += Gap + $"{Key(PromptAction.Carry)} Pick up";

            return prompt;
        }

        // Looking at a delivery box on the floor
        DecorBox box = hit.collider.GetComponentInParent<DecorBox>();
        if (box != null && hit.distance <= catDistance)
            return $"Pick up {box.Item.ItemName} box [{InputPrompts.Get(PromptAction.Carry)}]";

        OpenSign sign = hit.collider.GetComponentInParent<OpenSign>();
        if (sign != null && hit.distance <= deskDistance)
        {
            // The sign asks DayManager what to say, because the answer depends on the phase
            return sign.GetPrompt(InputPrompts.Get(PromptAction.Click));
        }

        // Looking at the shop PC: sit down at it
        ShopComputer computer = hit.collider.GetComponentInParent<ShopComputer>();
        if (computer != null && hit.distance <= deskDistance)
        {
            if (PlaytimeManager.IsEvening) return "The computer is off for tonight";
            return $"Use computer [{InputPrompts.Get(PromptAction.Click)}]";
        }

        // Standing up and looking at a stamp or the register: clicking takes the seat
        if (!DealMode.IsOpen && hit.distance <= deskDistance && ReceptionDesk.IsDeskControl(hit.collider))
        {
            bool inPlace = DealMode.Instance != null && DealMode.Instance.PlayerInPlace();
            return inPlace
                ? $"Sit at desk [{InputPrompts.Get(PromptAction.Click)}]"
                : "Stand behind the desk";
        }

        // 2. Looking at a button: stamps, money slots, the drawer
        WorldSpaceUIButton button = hit.collider.GetComponent<WorldSpaceUIButton>();
        if (hit.distance <= deskDistance && button != null)
        {
            // Use the button's own label as the verb: "Approve [Click]", "Decline [Click]".
            // The prompt then says exactly what the click will do, not just "Choose".
            // No deal on the desk, or money already being counted: the stamps do nothing
            if (button.GetComponent<DealStamp>() != null &&
                (ReceptionDesk.Instance == null || !ReceptionDesk.Instance.HasOpenDeal ||
                 (CashRegister.Instance != null && CashRegister.Instance.IsWaiting)))
                return "";

            // A grey stamp explains itself instead of offering a click
            DealStamp stamp = button.GetComponent<DealStamp>();
            if (stamp != null && stamp.BlockReason != "") return $"Can't approve: {stamp.BlockReason}";

            TMP_Text label = button.GetComponentInChildren<TMP_Text>();

            // The drawer front has no label of its own. It only does something during a payment.
            CashRegister register = button.GetComponentInParent<CashRegister>();
            if (register != null && (label == null || label.text == ""))
                return register.IsWaiting ? $"Close drawer [{InputPrompts.Get(PromptAction.Click)}]" : "";

            string verb = label != null && label.text != "" ? TitleCase(label.text) : "Choose";
            return $"{verb} [{InputPrompts.Get(PromptAction.Click)}]";
        }

        // 3. Looking at a customer (or the cat they are holding)
        CustomerAI customer = hit.collider.GetComponentInParent<CustomerAI>();
        if (customer != null && hit.distance <= deskDistance)
        {
            bool atFront = CustomerQueueManager.Instance != null
                           && CustomerQueueManager.Instance.GetCurrentCustomerAtDesk() == customer;

            return atFront
                ? $"Talk [{InputPrompts.Get(PromptAction.CompleteDeal)}]"
                : "Waiting in line";
        }

        // 4. Looking at the reception desk
        if (hit.distance <= deskDistance && hit.collider.GetComponentInParent<ReceptionDesk>() != null)
        {
            bool customerWaiting = CustomerQueueManager.Instance != null
                                   && CustomerQueueManager.Instance.GetCurrentCustomerAtDesk() != null;

            if (customerWaiting) return $"Serve customer [{InputPrompts.Get(PromptAction.CompleteDeal)}]";
            if (DealMode.IsOpen) return "";   // already sitting, nothing to say

            bool behindDesk = DealMode.Instance != null && DealMode.Instance.PlayerInPlace();
            return behindDesk
                ? $"Sit at desk [{InputPrompts.Get(PromptAction.CompleteDeal)}]"
                : "No customer waiting";
        }

        return "";
    }

    // "TAKE IN" -> "Take in": button labels are in capitals, prompts are in sentence case
    private static string TitleCase(string text)
    {
        string lower = text.ToLowerInvariant();
        return char.ToUpperInvariant(lower[0]) + lower.Substring(1);
    }

    private const string Gap = "     ";   // the space between two actions

    // "[Q]" in bold, using the player's real key
    private static string Key(PromptAction action) => $"<b>[{InputPrompts.Get(action)}]</b>";

    // "[Hold Q] Feed 8 GP", or "Fully fed" when there is nothing left to buy
    private static string CareText(BaseCat cat, bool feeding)
    {
        bool canUpgrade = feeding ? cat.CanUpgradeFeeding : cat.CanUpgradeCleanliness;
        if (!canUpgrade) return feeding ? "Fully fed" : "Fully clean";

        string key = InputPrompts.Get(feeding ? PromptAction.Feed : PromptAction.Clean);
        string verb = feeding ? "Feed" : "Clean";
        return $"<b>[Hold {key}]</b> {verb} {CareRules.NextCost(cat, feeding)} GP";
    }
}
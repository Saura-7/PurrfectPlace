using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Draws the deal monitor at the reception desk. It only DISPLAYS a deal:
/// ReceptionDesk decides the prices and what Accept / Decline do, then calls one of the Show methods.
///
/// Layout (top to bottom):
///   [ HEADER bar: kind of deal, coloured ]
///   customer name            (adoptions only)
///   (Life tag) (Wish tag)    (adoptions only)
///   cat name · personality · care tier
///   (trait) (trait)
///   YOU GET / YOU PAY
///   BIG NUMBER
///   details (worth, can you afford it)
///
/// When there is no deal, the screen stays ON and shows a small idle message instead.
/// Put this script on the screen background (MonitorPanel), which is always on:
///   MonitorPanel   (this script, the cream background)
///    ├─ DealContent  (header, body, buttons; ReceptionDesk turns it on/off)
///    └─ IdleContent  (shown whenever DealContent is off)
/// </summary>
public class DealScreen : MonoBehaviour
{
    [Header("On / idle")]
    [SerializeField] private GameObject dealContent;        // the same object as ReceptionDesk's "Deal UI Panel"
    [SerializeField] private GameObject idleContent;        // shown when there is no deal
    [SerializeField] private TextMeshProUGUI idleText;      // "Waiting for customers..."

    [Header("Header")]
    [SerializeField] private Image headerBar;              // the coloured strip at the top
    [SerializeField] private TextMeshProUGUI headerTitle;  // "ADOPTION"
    [SerializeField] private TextMeshProUGUI headerNote;   // "Customer wants this cat"

    [Header("The customer (adoptions only)")]
    [SerializeField] private GameObject[] customerParts;   // shown only for adoptions: name, tag row, divider
    [SerializeField] private TextMeshProUGUI customerName; // "Cem · Busy professional"
    [SerializeField] private Image lifeChip;
    [SerializeField] private TextMeshProUGUI lifeLabel;
    [SerializeField] private Image wishChip;
    [SerializeField] private TextMeshProUGUI wishLabel;
    [SerializeField] private Color lifeChipColor = new Color32(0x7A, 0x6E, 0x66, 0xFF);   // warm gray

    [Header("The cat")]
    [SerializeField] private TextMeshProUGUI traitsText;   // "Noodle · Playful · Neglected"
    [SerializeField] private TextMeshProUGUI careText;     // only used on rent day
    [SerializeField] private GameObject traitRow;          // the object holding the two trait chips
    [SerializeField] private Image[] traitChips;           // two chips
    [SerializeField] private TextMeshProUGUI[] traitLabels; // the text inside each, same order
    [SerializeField] private Color unknownChipColor = new Color32(0xB5, 0xAD, 0xA5, 0xFF);   // light gray

    [Header("The money")]
    [SerializeField] private TextMeshProUGUI amountLabel;  // "YOU GET" / "YOU PAY"
    [SerializeField] private TextMeshProUGUI amountText;   // "+75 GP" (the biggest text on the screen)
    [SerializeField] private TextMeshProUGUI detailText;   // "Fee 60 · Donation 15" ...

    [Header("Buttons")]
    [SerializeField] private TextMeshProUGUI acceptLabel;  // the verb on the accept button: APPROVE / BUY / TAKE IN
    [SerializeField] private TextMeshProUGUI declineNote;  // "-3 reputation" under the decline button

    [Header("Colours (header bar = kind of deal)")]
    [SerializeField] private Color adoptionColor = new Color32(0xE8, 0x83, 0xA6, 0xFF);   // pink
    [SerializeField] private Color buyColor      = new Color32(0xE9, 0xA2, 0x3B, 0xFF);   // amber
    [SerializeField] private Color strayColor    = new Color32(0x9A, 0x94, 0x8A, 0xFF);   // gray
    [SerializeField] private Color gainColor     = new Color32(0x3F, 0xA2, 0x8C, 0xFF);   // green: money in
    [SerializeField] private Color costColor     = new Color32(0xE8, 0x83, 0x6A, 0xFF);   // coral: money out / a problem

    // ==========================================
    // IDLE SCREEN
    // ==========================================

    // LateUpdate runs after ReceptionDesk has opened or closed the deal this frame,
    // so the idle screen always matches. ReceptionDesk doesn't need to know the idle screen exists.
    private void LateUpdate()
    {
        if (dealContent == null || idleContent == null) return;

        bool showingDeal = dealContent.activeSelf;
        if (idleContent.activeSelf == showingDeal) idleContent.SetActive(!showingDeal);   // only change when needed

        if (!showingDeal && idleText != null)
        {
            string message = IdleMessage();
            if (idleText.text != message) idleText.text = message;   // only touch the text when it changes
        }
    }

    private string IdleMessage()
    {
        bool customerWaiting = CustomerQueueManager.Instance != null
                               && CustomerQueueManager.Instance.GetCurrentCustomerAtDesk() != null;
        if (customerWaiting) return $"Next customer, please!\n<size=60%>Talk to them [{InputPrompts.Get(PromptAction.CompleteDeal)}]</size>";

        DayManager day = DayManager.Instance;
        if (day != null && day.Phase == DayPhase.Prep) return "Shop closed\n<size=60%>Open the shop at the sign</size>";
        if (day != null && day.Phase == DayPhase.Evening) return "Shop closed\n<size=60%>See you tomorrow!</size>";
        return "Waiting for customers...";
    }

    // ==========================================
    // THE THREE KINDS OF DEAL
    // ==========================================

    /// <summary>A Taker wants to adopt one of your cats.</summary>
    public void ShowAdoption(BaseCat cat, int fee, AdopterData card, int starBonus)
    {
        SetHeader("ADOPTION", "Customer wants this cat", adoptionColor);
        SetCustomer(card);
        SetCat(cat);

        SetAmount("YOU GET", $"+{fee} GP", gainColor);
        SetDetails(starBonus > 0 ? $"Includes <b>+{starBonus} GP</b> because she is a star" : "");

        SetButtons("APPROVE");
    }

    /// <summary>A Giver wants to sell you a cat.</summary>
    public void ShowPurchase(BaseCat cat, int price, int worth, int gp, int freeCages)
    {
        SetHeader("BUY A CAT", "Giver is selling", buyColor);
        SetCustomer(null);
        SetCat(cat);
        SetAmount("YOU PAY", $"-{price} GP", costColor);

        // Show both numbers and let the player compare. We never say "good deal" or "bad deal".
        SetDetails($"Worth now: about {worth} GP\n{CanYouLine(gp, price, freeCages)}");

        SetButtons("BUY");
    }

    /// <summary>Someone found a stray outside and gives it to you for free.</summary>
    public void ShowStray(BaseCat cat, int gp, int freeCages)
    {
        SetHeader("STRAY FOUND", "Found outside", strayColor);
        SetCustomer(null);
        SetCat(cat);
        SetAmount("YOU PAY", "Free", gainColor);
        SetDetails($"Arrives hungry and dirty\n{CanYouLine(gp, 0, freeCages)}");
        SetButtons("TAKE IN");
    }

    /// <summary>The landlord wants the rent. There is no cat, so those lines say something else.</summary>
    public void ShowRent(int due, int gp)
    {
        SetHeader("RENT", "Landlord is here", strayColor);
        SetCustomer(null);
        traitRow.SetActive(false);
        traitsText.text = "Shop rent";
        careText.gameObject.SetActive(true);
        careText.text = "Count it out from the register";
        SetAmount("YOU PAY", $"-{due} GP", costColor);
        SetDetails($"You have {gp} GP");
        SetButtons("PAY");
    }

    // ==========================================
    // SHARED PIECES
    // ==========================================

    private void SetHeader(string title, string note, Color color)
    {
        headerTitle.text = title;
        headerNote.text = note;
        headerBar.color = color;
    }

    // Fills in the customer's name and tags. With no card (Givers, rent) those parts are hidden.
    private void SetCustomer(AdopterData card)
    {
        foreach (GameObject part in customerParts) part.SetActive(card != null);
        if (card == null) return;

        customerName.text = $"<b>{card.displayName}</b> · {card.archetype}";
        lifeLabel.text = card.lifeTag;
        lifeChip.color = lifeChipColor;
        wishLabel.text = card.wishTag;
        // The wish chip wears the colour of the trait they love, so a good match is easy to spot
        wishChip.color = card.loves != null ? card.loves.color : lifeChipColor;
    }

    private void SetCat(BaseCat cat)
    {
        string rare = cat.IsRare ? "<color=#E9A23B><b>RARE</b></color> · " : "";
        if (cat.IsStar) rare = "<color=#E9A23B><b>STAR</b></color> · " + rare;
        if (!string.IsNullOrEmpty(cat.CatName)) rare = $"<b>{cat.CatName}</b> · " + rare;   // a former resident keeps its name
        traitsText.text = $"{rare}{cat.Behavior} · {CareRules.ColoredName(CareRules.TierOf(cat.TotalCare))}";
        careText.gameObject.SetActive(false);
        DrawTraits(cat);
    }

    // A known trait shows its name and colour. An unknown one shows a gray "?".
    private void DrawTraits(BaseCat cat)
    {
        traitRow.SetActive(cat.Traits.Length > 0);

        for (int i = 0; i < traitChips.Length; i++)
        {
            bool exists = i < cat.Traits.Length;
            traitChips[i].gameObject.SetActive(exists);
            if (!exists) continue;

            bool known = i < cat.KnownTraits;
            traitLabels[i].text = known ? cat.Traits[i].traitName : "?";
            traitChips[i].color = known ? cat.Traits[i].color : unknownChipColor;
        }
    }

    // An empty details line is switched off, so it doesn't leave a gap
    private void SetDetails(string details)
    {
        detailText.gameObject.SetActive(details != "");
        detailText.text = details;
    }

    private void SetAmount(string label, string amount, Color color)
    {
        amountLabel.text = label;
        amountText.text = amount;
        amountText.color = color;
    }

    private void SetButtons(string acceptVerb)
    {
        // The buttons are gone for now, so these labels may not exist. Skip them if so.
        if (acceptLabel != null) acceptLabel.text = acceptVerb;
        if (declineNote != null) declineNote.text = "";   // saying no costs nothing
    }

    // "You have 160 GP · 1 free cage", with any problem in coral, so the player sees it BEFORE pressing Buy
    private string CanYouLine(int gp, int price, int freeCages)
    {
        string money = gp >= price ? $"You have {gp} GP" : $"<color={Hex(costColor)}>Only {gp} GP</color>";
        string space = freeCages > 0
            ? $"{freeCages} free cage{(freeCages == 1 ? "" : "s")}"
            : $"<color={Hex(costColor)}>No free cage</color>";
        return $"{money} · {space}";
    }

    // TextMeshPro colour tags need "#RRGGBB" text, so this turns a Color into that
    private static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);
}
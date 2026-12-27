using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shows the mood of the customer at the front of the line. It never makes them leave.
///
/// The bar drains only when ALL of these are true:
///   - it's day 3 or later (days 1 and 2 stay calm while the player learns)
///   - the shop is open (Open or Last call)
///   - this customer is waiting at the desk, at the front of the line
/// It keeps draining while you serve them.
///
/// What the player sees:
///   - a bar over the customer's head, going teal, then amber, then coral
///   - one toast when a quarter is left
///   - an empty bar keeps a small coral stub, so it still reads as "unhappy"
/// </summary>
[RequireComponent(typeof(CustomerAI))]
public class CustomerPatience : MonoBehaviour
{
    [Header("Rules")]
    [SerializeField] private float patienceSeconds = 60f;   // seconds at the desk for the bar to run empty
    [SerializeField] private int startDay = 3;              // no patience before this day
    [SerializeField] private float showBarBelow = 1f;       // the bar appears when patience drops under this (1 = right away)
    [SerializeField] private float warnBelow = 0.25f;       // the warning toast fires under this

    [Header("Bar (a small world-space canvas above the head)")]
    [SerializeField] private GameObject barRoot;   // the canvas object: shown and hidden
    [SerializeField] private Image barFill;        // a Sliced Image stretched across the bar (anchors 0,0 to 1,1)
    [SerializeField] private Color fullColor = new Color32(0x3F, 0xA2, 0x8C, 0xFF);   // teal: happy to wait
    [SerializeField] private Color calmColor = new Color32(0xE9, 0xA2, 0x3B, 0xFF);   // amber
    [SerializeField] private Color angryColor = new Color32(0xE8, 0x83, 0x6A, 0xFF);  // coral
    [SerializeField] private TipData patienceTip;   // shown the first time any patience bar appears

    [Header("Reward for quick service (adopters only)")]
    [SerializeField] private int happyTip = 2;    // bar still above half
    [SerializeField] private int okayTip = 1;     // bar above the warning level

    private CustomerAI customer;
    private float patience = 1f;   // 1 = happy, 0 = fed up (they still wait)
    private bool warned;           // the warning toast only fires once

    // False on the calm first days, when no bar is shown
    public bool CountsToday => DayManager.Instance != null && DayManager.Instance.Day >= startDay;

    // The GP this customer adds if the deal is finished right now
    public int Tip
    {
        get
        {
            if (!CountsToday) return 0;
            if (patience > 0.5f) return happyTip;
            if (patience > warnBelow) return okayTip;
            return 0;
        }
    }

    // What they say on the way out ("" on days without patience)
    public string MoodLine
    {
        get
        {
            if (!CountsToday) return "";
            if (patience > 0.5f) return "\"That was quick, thank you!\"";
            if (patience > warnBelow) return "\"Thanks, we'll be off.\"";
            return "\"Finally... thank you.\"";
        }
    }

    private void Awake()
    {
        customer = GetComponent<CustomerAI>();
        if (barRoot != null) barRoot.SetActive(false);
    }

    private void Update()
    {
        bool waiting = IsWaitingAtDesk();

        if (waiting)
        {
            // Time.deltaTime is 0 while paused, so patience freezes with the game.
            // Mathf.Max stops the number going below 0.
            patience = Mathf.Max(0f, patience - Time.deltaTime / patienceSeconds);

            if (!warned && patience <= warnBelow)
            {
                warned = true;
                MessageUI.Notify("A customer is getting impatient at the desk", ToastKind.Warning);
            }
        }

        ShowBar(waiting && patience <= showBarBelow);
        if (barFill != null)
        {
            // Shrink the fill from the right by moving its right anchor: 1 = full width, 0.5 = half.
            // (Unlike a Filled image, this keeps the rounded corners of a Sliced sprite sharp.)
            Vector2 max = barFill.rectTransform.anchorMax;
            barFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp(patience, 0.08f, 1f), max.y);
            // Teal (full) → amber (half) → coral (fed up).
            // Two blends: the top half goes amber→teal, the bottom half coral→amber.
            barFill.color = patience > 0.5f
                ? Color.Lerp(calmColor, fullColor, (patience - 0.5f) / 0.5f)
                : Color.Lerp(angryColor, calmColor, patience / 0.5f);
        }
    }

    private void LateUpdate()
    {
        // "Billboard": turn the bar to face the camera, so it's never seen edge-on or mirrored
        if (barRoot != null && barRoot.activeSelf && Camera.main != null)
            barRoot.transform.rotation = Camera.main.transform.rotation;
    }

    // Is this customer standing at the desk, at the front, on a day with patience?
    private bool IsWaitingAtDesk()
    {
        DayManager days = DayManager.Instance;
        if (days == null || days.Day < startDay) return false;
        if (days.Phase != DayPhase.Open && days.Phase != DayPhase.LastCall) return false;

        if (customer.currentState != CustomerAI.CustomerState.WaitingAtRegister) return false;
        if (customer.IsSayingGoodbye) return false;
        if (CustomerQueueManager.Instance == null || CustomerQueueManager.Instance.GetCurrentCustomerAtDesk() != customer) return false;
        if (ReceptionDesk.Instance == null) return false;

        return true;
    }

    private void ShowBar(bool show)
    {
        if (barRoot == null || barRoot.activeSelf == show) return;
        barRoot.SetActive(show);
        if (show)
        {
            Juice.PopIn(barRoot.transform);   // a small pop so the eye notices it
            TipCard.Show(patienceTip);       // only does anything the very first time
        }
    }
}
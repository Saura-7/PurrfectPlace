using UnityEngine;

/// <summary>
/// One fixed spot in the play area where a decor item can be bought.
/// The DecorMonitor calls TryBuy() when the player presses Buy on the screen.
/// Beta version of decor: the full game replaces this with free pick-up-and-place.
/// </summary>
public class DecorSlot : MonoBehaviour
{
    [Header("Item")]
    [SerializeField] private string itemName = "Cat Scratcher";
    [SerializeField] private int price = 100;
    [SerializeField] private string description = "Makes the shop cozier";   // one short line on the shop PC card

    [Header("Optional")]
    [SerializeField] private DecorSlot requires;   // must be bought first (e.g. the 5th cage needs the 4th)

    [Header("What arrives in the box")]
    [SerializeField] private GameObject itemPrefab;   // the cage or decor that comes out of the box (placed on day 2)
    public GameObject ItemPrefab => itemPrefab;
    
    [SerializeField] private bool isCage;   // when placed, its CatHolder is added to the CageManager
    public bool IsCage => isCage;    

    // Read-only values the monitor uses to draw its rows
    public string ItemName => itemName;
    public int Price => price;
    public string Description => description;
    public bool IsBought { get; private set; }
    public bool IsAvailable => requires == null || requires.IsBought;   // can it be bought yet?
    public string RequiresName => requires != null ? requires.ItemName : "";

    // Returns true if the item was bought
    public bool TryBuy()
    {
        if (IsBought) return false;

        if (!IsAvailable)
        {
            MessageUI.Notify($"Buy {requires.ItemName} first");
            return false;
        }

        int gp = CoreEconomySystem.Instance.GetGP("DecorSlot");
        if (gp < price)
        {
            MessageUI.Notify($"Need {price} GP for {itemName}", ToastKind.Bad);
            return false;
        }

        // Check for room BEFORE taking money, so a full drop-off never eats GP
        if (DropOffZone.Instance == null || !DropOffZone.Instance.HasRoom(1))
        {
            MessageUI.Notify("The drop-off is full. Move a box first.", ToastKind.Bad);
            return false;
        }

        // A negative amount means spending. This is the GP sink: the money leaves the game for good
        CoreEconomySystem.Instance.ModifyGP(-price, "DecorSlot");
        AudioManager.Play(Sfx.CoinsOut);

        IsBought = true;
        DropOffZone.Instance.Deliver(this, 1);
        MessageUI.Notify($"Bought {itemName}! It's waiting at the drop-off.", ToastKind.Good);
        return true;
    }
}
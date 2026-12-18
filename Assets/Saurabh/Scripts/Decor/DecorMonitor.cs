using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

/// <summary>
/// The decor catalog screen. It shows one row per DecorSlot and forwards Buy presses to the slot.
/// The player aims at a Buy button with the crosshair and presses the deal key, the same as the deal monitor.
/// </summary>
public class DecorMonitor : MonoBehaviour
{
    // One row on the screen. [Serializable] makes it appear as a group in the Inspector.
    [Serializable]
    public class Row
    {
        public DecorSlot slot;
        public TextMeshProUGUI nameText;
        public TextMeshProUGUI priceText;
        public TextMeshProUGUI descText;     // optional: the one-line "what it does" on the card
        public TextMeshProUGUI buttonLabel;
        public Image buttonImage;
        public WorldSpaceUIButton buyButton;
    }

    // One tab at the top of the screen, and the page of cards it shows
    [Serializable]
    public class Tab
    {
        public WorldSpaceUIButton button;   // the tab itself (clicked with the mouse on the shop PC)
        public Image buttonImage;           // coloured to show which tab is open
        public GameObject page;             // the cards for this tab; the other pages are switched off
    }

    [Header("Screen")]
    [SerializeField] private TextMeshProUGUI gpText;
    [SerializeField] private List<Row> rows = new List<Row>();

    [Header("Decor catalogue (cards are spawned from a template)")]
    [SerializeField] private List<DecorSlot> decorSlots = new List<DecorSlot>(); // one card per slot, in this order
    [SerializeField] private DecorRowView rowTemplate;   // the switched-off master card
    [SerializeField] private RectTransform content;      // the Content object the cards go inside
    [SerializeField] private RectTransform viewport;     // the Viewport object: the window the cards scroll behind
    [SerializeField] private float scrollStep = 0.15f;   // how far one wheel notch moves the list (about one card)
    [SerializeField] private RectTransform scrollTrack;    // the thin strip beside the cards
    [SerializeField] private RectTransform scrollHandle;   // the block inside it that moves

    [Header("Tabs")]
    [SerializeField] private List<Tab> tabs = new List<Tab>();
    [SerializeField] private Color activeTabColor = new Color32(0x2C, 0x8C, 0x88, 0xFF);  // teal
    [SerializeField] private Color idleTabColor = new Color32(0xE6, 0xE1, 0xD6, 0xFF);    // light grey

    [Header("Button colours")]
    [SerializeField] private Color buyColor = new Color(1f, 0.6f, 0.4f);        // coral FF9966
    [SerializeField] private Color disabledColor = new Color(0.85f, 0.85f, 0.85f); // light grey

    private void Start()
    {
        BuildDecorRows();   // must come first, so the new cards are in 'rows' before their buttons are hooked up
        UpdateRowColliders();   // cards that start outside the window must not be clickable
        UpdateScrollbar();      // show the bar at the right size from the start
        foreach (Row row in rows)
        {
            // Copy the loop variable so each button remembers its OWN row
            Row thisRow = row;
            row.buyButton.onClick.AddListener(() => OnBuyPressed(thisRow));
        }

        for (int i = 0; i < tabs.Count; i++)
        {
            int index = i;   // copy, so each tab button remembers its OWN number (same reason as thisRow above)
            tabs[i].button.onClick.AddListener(() => ShowTab(index));
        }
        ShowTab(0);

        // Redraw whenever GP changes
        if (CoreEconomySystem.Instance != null)
            CoreEconomySystem.Instance.OnEconomyUpdated += Refresh;

        Refresh();
    }

    private void OnDestroy()
    {
        // Stop listening when this object is destroyed (for example on Play Again)
        if (CoreEconomySystem.Instance != null)
            CoreEconomySystem.Instance.OnEconomyUpdated -= Refresh;
    }

    private void OnBuyPressed(Row row)
    {
        row.slot.TryBuy();

        // TryBuy changes GP BEFORE it marks the item as bought, so redraw once more now
        Refresh();
    }

    private void Refresh()
    {
        int gp = CoreEconomySystem.Instance != null
            ? CoreEconomySystem.Instance.GetGP("DecorMonitor")
            : 0;

        if (gpText != null) gpText.text = $"GP: {gp}";

        foreach (Row row in rows)
        {
            DecorSlot slot = row.slot;

            // Name and price come from the slot, so there is only one place to change them
            row.nameText.text = slot.ItemName;
            row.priceText.text = $"{slot.Price} GP";
            if (row.descText != null) row.descText.text = slot.Description;

            if (slot.IsBought)
            {
                row.buttonLabel.text = "BOUGHT";
                row.buttonImage.color = disabledColor;
            }
            else if (!slot.IsAvailable)
            {
                row.buttonLabel.text = "LOCKED";
                row.buttonImage.color = disabledColor;
            }
            else if (gp < slot.Price)
            {
                row.buttonLabel.text = $"Need {slot.Price - gp} more";
                row.buttonImage.color = disabledColor;
            }
            else
            {
                row.buttonLabel.text = "BUY";
                row.buttonImage.color = buyColor;
            }
        }
    }

    // Makes one card per DecorSlot by copying the template, and adds it to 'rows'
    // so Refresh, Buy and the prompt text treat it like a hand-made row.
    private void BuildDecorRows()
    {
        if (rowTemplate == null || content == null) return;   // nothing set up, so do nothing

        foreach (DecorSlot slot in decorSlots)
        {
            // false = keep the template's own size and scale, not its world position
            DecorRowView view = Instantiate(rowTemplate, content, false);
            view.gameObject.SetActive(true);              // the template is switched off, so its copy starts off too
            view.gameObject.name = "Row_" + slot.ItemName;

            rows.Add(new Row
            {
                slot = slot,
                nameText = view.nameText,
                priceText = view.priceText,
                descText = view.descText,
                buttonLabel = view.buttonLabel,
                buttonImage = view.buttonImage,
                buyButton = view.buyButton
            });
        }

        // Layouts normally update at the end of the frame. Force it now so Content has its real height.
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
    }

    private void Update()
    {
        // Only scroll while the player is sitting at the shop PC and the Decor page is showing
        if (!ShopComputer.IsOpen || content == null || !content.gameObject.activeInHierarchy) return;
        if (Mouse.current == null) return;   // no mouse plugged in

        float wheel = Mouse.current.scroll.ReadValue().y;   // up is positive, down is negative
        if (wheel == 0f) return;

        // Mathf.Sign gives just +1 or -1, so every mouse and platform moves the same distance per notch
        float direction = Mathf.Sign(wheel);

        Vector2 pos = content.anchoredPosition;
        pos.y -= direction * scrollStep;   // wheel up moves the list down, like every other scroll list

        // The list may only move between "first card at the top" (0) and "last card at the bottom"
        float maxScroll = Mathf.Max(0f, content.rect.height - viewport.rect.height);
        pos.y = Mathf.Clamp(pos.y, 0f, maxScroll);

        content.anchoredPosition = pos;
        UpdateRowColliders();
        UpdateScrollbar();      // move the handle every time the list moves
    }

    // Sizes and places the scrollbar handle to match how much of the list is showing
    private void UpdateScrollbar()
    {
        if (scrollTrack == null || scrollHandle == null || viewport == null) return;

        float contentHeight = content.rect.height;
        float viewHeight = viewport.rect.height;

        // If everything fits in the window there is nothing to scroll, so hide the bar.
        // The small extra (0.01, about one gap) stops a bar appearing when the list is only a hair too tall.
        bool needed = contentHeight > viewHeight + 0.01f;
        scrollTrack.gameObject.SetActive(needed);
        if (!needed) return;

        float trackHeight = scrollTrack.rect.height;

        // The handle is as tall as the visible part is of the whole list
        float handleHeight = trackHeight * (viewHeight / contentHeight);
        handleHeight = Mathf.Max(handleHeight, trackHeight * 0.1f);   // never shrink to a sliver

        // How far down the list is scrolled: 0 = top, 1 = bottom
        float maxScroll = contentHeight - viewHeight;
        float fraction = Mathf.Clamp01(content.anchoredPosition.y / maxScroll);

        // sizeDelta.x keeps the side margins we set; only the height changes.
        // The handle hangs from the top of the track, so moving down is a negative Y.
        scrollHandle.sizeDelta = new Vector2(scrollHandle.sizeDelta.x, handleHeight);
        scrollHandle.anchoredPosition = new Vector2(0f, -(trackHeight - handleHeight) * fraction);
    }

    // A mask hides the pixels of cards outside the window but not their colliders,
    // so a Buy button that has scrolled out of view could still be clicked. Switch those off.
    private void UpdateRowColliders()
    {
        if (viewport == null) return;

        foreach (Row row in rows)
        {
            // Only the spawned cards live inside Content. The cage rows on the Upgrades page are left alone.
            if (row.buyButton == null || !row.buyButton.transform.IsChildOf(content)) continue;

            // Turn the button's world position into the Viewport's own space, then check it is inside the window
            Vector3 local = viewport.InverseTransformPoint(row.buyButton.transform.position);
            bool visible = local.y > viewport.rect.yMin && local.y < viewport.rect.yMax;

            row.buyButton.GetComponent<Collider>().enabled = visible;
        }
    }

    // Show one tab's page and hide the others.
    // so their colliders can't be clicked by accident.
    private void ShowTab(int index)
    {
        for (int i = 0; i < tabs.Count; i++)
        {
            bool open = i == index;
            if (tabs[i].page != null) tabs[i].page.SetActive(open);
            if (tabs[i].buttonImage != null) tabs[i].buttonImage.color = open ? activeTabColor : idleTabColor;
        }
    }

    // The prompt line asks this when the player looks at something on the monitor
    public string GetPrompt(Collider hitCollider, string key)
    {
        foreach (Row row in rows)
        {
            // Is the thing the player is looking at THIS row's Buy button?
            if (row.buyButton.gameObject != hitCollider.gameObject) continue;

            if (row.slot.IsBought) return "Already in your shop";
            if (!row.slot.IsAvailable) return $"Buy {row.slot.RequiresName} first";
            return $"Buy [{key}]";
        }

        return "";
    }
}
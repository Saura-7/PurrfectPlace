using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class CashRegister : MonoBehaviour
{
    public static CashRegister Instance { get; private set; }

    [SerializeField] private Transform drawer;
    [SerializeField] private float closedZ = -0.0634f;
    [SerializeField] private float openZ = 0.2487f;
    [SerializeField] private float slideTime = 0.2f;
    [SerializeField] private Collider[] slotColliders;   // the 5 money slots
    [SerializeField] private int maxExtra = 20;          // overpay above this and the customer hands it back

    [Header("Money that flies to the desk")]
    [SerializeField] private Transform moneyPile;        // empty object on the desk top
    [SerializeField] private float flyTime = 0.25f;
    [SerializeField] private float flyHeight = 0.12f;    // how high the arc goes
    [SerializeField] private float columnGap = 0.16f;    // space between the five piles

    public bool IsOpen { get; private set; }
    public bool IsWaiting { get; private set; }          // a payment needs settling
    public int Price { get; private set; }
    public int Paid { get; private set; }
    public int ChangeDue { get; private set; }
    public int Giving { get; private set; }
    public event Action<int> Finished;                   // sends how much EXTRA was given
    public event Action Changed;                         // the screen listens to this

    private readonly Stack<int> added = new Stack<int>();
    private readonly Stack<GameObject> pieces = new Stack<GameObject>();   // the visible notes and coins
    private Coroutine slide;
    private static bool changeHintShown;   // each tip is shown only once
    private static bool payHintShown;

    private void Awake()
    {
        Instance = this;
        SetDrawerZ(closedZ);
        SetSlots(false);
    }

    private void Update()
    {
        if (!IsOpen || !DealMode.IsOpen) return;
        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) TryFinish();
        else if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame) Undo();
    }

    // The deal calls this after the green stamp
    public void BeginPayment(int price, int paid, int changeDue)
    {
        Price = price;
        Paid = paid;
        ChangeDue = changeDue;
        Giving = 0;
        added.Clear();
        ClearPile();
        IsWaiting = true;
        Open();               // the drawer slides out by itself
        Changed?.Invoke();

        ShowHint();
    }

    // Tells a new player what to count. paid = 0 means the shop is the one paying.
    private void ShowHint()
    {
        if (ChangeDue == 0) return;   // nothing to count, the screen says NONE

        if (Paid == 0 && !payHintShown)
        {
            payHintShown = true;
            MessageUI.Notify("Count out their PRICE, then press Space. Right click undoes.", ToastKind.Info);
        }
        else if (Paid > 0 && !changeHintShown)
        {
            changeHintShown = true;
            MessageUI.Notify("Count out the CHANGE, then press Space. Right click undoes.", ToastKind.Info);
        }
    }

    // The drawer front calls this (the Inspector links to it by name)
    public void ToggleDrawer()
    {
        if (!DealMode.IsOpen || !IsWaiting) return;
        TryFinish();   // it's already open, so clicking it means "I'm done"
    }

    // Each slot calls this with its own value
    public void AddMoney(int value)
    {
        if (!IsOpen || !DealMode.IsOpen) return;
        added.Push(value);
        Giving += value;
        SpawnMoney(value);
        Changed?.Invoke();
    }

    public void Undo()
    {
        if (!IsOpen || added.Count == 0) return;
        Giving -= added.Pop();
        if (pieces.Count > 0) Destroy(pieces.Pop());   // take the last piece off the desk
        Changed?.Invoke();
    }

    // Shuts and empties the register (deal finished, cancelled or lost)
    public void Clear()
    {
        if (IsOpen) AudioManager.Play(Sfx.DrawerSlide);   // only if it really has to shut
        IsOpen = false;
        IsWaiting = false;
        Price = Paid = ChangeDue = Giving = 0;
        added.Clear();
        ClearPile();
        SetSlots(false);
        Slide(closedZ);
        Changed?.Invoke();
    }

    // Makes a grey-box note or coin and sends it from its slot to the desk
    private void SpawnMoney(int value)
    {
        if (moneyPile == null) return;   // not set up in the Inspector: skip the visuals

        // 1 and 5 are coins (flat cylinders), the rest are notes (flat boxes)
        bool coin = value < 10;
        GameObject piece = GameObject.CreatePrimitive(coin ? PrimitiveType.Cylinder : PrimitiveType.Cube);
        piece.name = $"Money {value}";
        piece.transform.localScale = coin ? new Vector3(0.045f, 0.003f, 0.045f)
                                          : new Vector3(0.14f, 0.005f, 0.07f);

        // Primitives come with a collider, which would block the crosshair
        Collider col = piece.GetComponent<Collider>();
        col.enabled = false;
        Destroy(col);

        // A property block tints this one object without creating a new material
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor", MoneyColor(value));
        piece.GetComponent<Renderer>().SetPropertyBlock(block);

        // Each value gets its own column, and pieces of the same value stack upwards
        int sameValue = 0;
        foreach (GameObject other in pieces)
            if (other.name == piece.name) sameValue++;

        Vector3 end = moneyPile.position
                    + moneyPile.right * (Column(value) - 2) * columnGap
                    + Vector3.up * sameValue * 0.008f;

        piece.transform.SetPositionAndRotation(SlotPosition(value), moneyPile.rotation);
        pieces.Push(piece);
        StartCoroutine(Fly(piece.transform, piece.transform.position, end));
    }

    private IEnumerator Fly(Transform piece, Vector3 start, Vector3 end)
    {
        for (float t = 0f; t < flyTime; t += Time.deltaTime)
        {
            if (piece == null) yield break;   // undone or cleared while still in the air
            float p = t / flyTime;            // 0 at the start, 1 on arrival
            // Sin goes 0 -> 1 -> 0 over the trip, which gives the arc
            piece.position = Vector3.Lerp(start, end, p) + Vector3.up * Mathf.Sin(p * Mathf.PI) * flyHeight;
            yield return null;
        }
        if (piece != null) piece.position = end;
    }

    // Slots are named "Slot 1", "Slot 5"... so the name tells us which one to start from
    private Vector3 SlotPosition(int value)
    {
        foreach (Collider slot in slotColliders)
            if (slot.name == $"Slot {value}") return slot.transform.position;
        return drawer.position;   // fallback if a slot was renamed
    }

    private static int Column(int value)
    {
        switch (value)
        {
            case 1:  return 0;
            case 5:  return 1;
            case 10: return 2;
            case 50: return 3;
            default: return 4;   // 100
        }
    }

    private static Color MoneyColor(int value)
    {
        switch (value)
        {
            case 1:  return new Color32(0xC9, 0x8A, 0x4B, 0xFF);   // copper
            case 5:  return new Color32(0xD9, 0xD9, 0xDE, 0xFF);   // silver
            case 10: return new Color32(0x8F, 0xD6, 0xB4, 0xFF);   // mint
            case 50: return new Color32(0x8E, 0xC9, 0xE8, 0xFF);   // sky blue
            default: return new Color32(0xF2, 0x9E, 0x4C, 0xFF);   // tangerine
        }
    }

    private void ClearPile()
    {
        foreach (GameObject piece in pieces) Destroy(piece);
        pieces.Clear();
    }

    private void Open()
    {
        IsOpen = true;
        SetSlots(true);
        Slide(openZ);
        AudioManager.Play(Sfx.DrawerSlide);
    }

    private void TryFinish()
    {
        if (Giving < ChangeDue)
        {
            MessageUI.Notify($"Still owed {ChangeDue - Giving} GP", ToastKind.Bad);
            return;
        }
        int extra = Giving - ChangeDue;   // read it before Clear() wipes the numbers

        // Honest customer: a big mistake is handed back, a small one is yours to lose
        if (extra > maxExtra)
        {
            MessageUI.Notify($"\"That's {extra} GP too much!\" Right click to take it back.", ToastKind.Bad);
            return;   // leave TryFinish here, so the drawer stays open
        }

        if (extra > 0) MessageUI.Notify($"You gave {extra} GP too much", ToastKind.Bad);
        Clear();
        Finished?.Invoke(extra);
    }

    // Slots can only be aimed at while the drawer is open
    private void SetSlots(bool on)
    {
        foreach (Collider slot in slotColliders) slot.enabled = on;
    }
    
    private void Slide(float targetZ)
    {
        if (slide != null) StopCoroutine(slide);
        slide = StartCoroutine(SlideRoutine(targetZ));
    }

    private IEnumerator SlideRoutine(float targetZ)
    {
        float startZ = drawer.localPosition.z;
        for (float t = 0f; t < slideTime; t += Time.deltaTime)
        {
            SetDrawerZ(Mathf.Lerp(startZ, targetZ, Mathf.SmoothStep(0f, 1f, t / slideTime)));
            yield return null;   // wait one frame
        }
        SetDrawerZ(targetZ);
    }

    private void SetDrawerZ(float z)
    {
        Vector3 p = drawer.localPosition;
        p.z = z;
        drawer.localPosition = p;
    }
}
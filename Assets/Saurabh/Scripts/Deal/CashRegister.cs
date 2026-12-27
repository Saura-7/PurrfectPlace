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

    public bool IsOpen { get; private set; }
    public bool IsWaiting { get; private set; }          // a payment needs settling
    public int Price { get; private set; }
    public int Paid { get; private set; }
    public int ChangeDue { get; private set; }
    public int Giving { get; private set; }
    public event Action<int> Finished;                   // sends how much EXTRA was given
    public event Action Changed;                         // the screen listens to this

    private readonly Stack<int> added = new Stack<int>();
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
        Changed?.Invoke();
    }

    public void Undo()
    {
        if (!IsOpen || added.Count == 0) return;
        Giving -= added.Pop();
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
        SetSlots(false);
        Slide(closedZ);
        Changed?.Invoke();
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
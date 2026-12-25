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
    private static bool hintShown;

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
        Changed?.Invoke();

        if (!hintShown)
        {
            hintShown = true;
            MessageUI.Notify("Open the drawer and count out the CHANGE. Right click undoes.", ToastKind.Info);
        }
    }

    // The drawer front calls this
    public void ToggleDrawer()
    {
        if (!DealMode.IsOpen || !IsWaiting) return;
        if (IsOpen) TryFinish();
        else Open();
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
    }

    private void TryFinish()
    {
        if (Giving < ChangeDue)
        {
            MessageUI.Notify($"Still owed {ChangeDue - Giving} GP", ToastKind.Bad);
            return;
        }
        int extra = Giving - ChangeDue;   // read it before Clear() wipes the numbers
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
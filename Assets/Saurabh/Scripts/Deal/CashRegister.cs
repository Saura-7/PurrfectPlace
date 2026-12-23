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
    [SerializeField] private int changeDue = 0;   // the deal will set this later

    public bool IsOpen { get; private set; }
    public int Giving { get; private set; }
    public event Action<int> Finished;            // the deal will listen to this
    public event Action Changed;                  // the screen listens to this
    public int ChangeDue => changeDue;            // others can read it, not change it

    private readonly Stack<int> added = new Stack<int>();
    private Coroutine slide;

    private void Awake()
    {
        Instance = this;
        SetDrawerZ(closedZ);
    }

    private void Update()
    {
        if (!IsOpen || !DealMode.IsOpen) return;
        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) TryFinish();
    }

    // The drawer front calls this
    public void ToggleDrawer()
    {
        if (!DealMode.IsOpen) return;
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

    private void Open()
    {
        Giving = 0;
        added.Clear();
        IsOpen = true;
        Slide(openZ);
        Changed?.Invoke();
    }

    private void TryFinish()
    {
        if (Giving < changeDue)
        {
            MessageUI.Notify($"Still owed {changeDue - Giving} GP", ToastKind.Bad);
            return;
        }
        IsOpen = false;
        Slide(closedZ);
        Finished?.Invoke(Giving);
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
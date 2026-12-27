using System.Collections;
using UnityEngine;
using UnityEngine.Events;

[RequireComponent(typeof(WorldSpaceUIButton))]
public class DealStamp : MonoBehaviour
{
    [SerializeField] private Transform stampPoint;      // empty object resting on top of the papers
    [SerializeField] private GameObject inkMark;        // flat mark on the papers, starts hidden
    [SerializeField] private float hoverHeight = 0.25f; // how high the stamp lifts before it slams down

    public UnityEvent onStamped;                        // wired to AcceptDeal or RejectDeal in the Inspector

    private Vector3 restPos;
    private Quaternion restRot;

    // static = shared by both stamps, so you can't press Approve and Decline in the same moment
    private static bool anyStamping;

    private void Awake()
    {
        restPos = transform.position;     // remember the tray position so the stamp can go back
        restRot = transform.rotation;
        anyStamping = false;
        if (inkMark != null) inkMark.SetActive(false);
    }

    // Hooked up to the WorldSpaceUIButton's On Click event in the Inspector
    public void Stamp()
    {
        Debug.Log($"Stamp pressed. Deal mode open: {DealMode.IsOpen}, already stamping: {anyStamping}");
        if (anyStamping || !DealMode.IsOpen) return;
        if (CashRegister.Instance != null && CashRegister.Instance.IsWaiting) return;   // already approved
        if (ReceptionDesk.Instance == null || !ReceptionDesk.Instance.HasOpenDeal) return;   // nothing to stamp yet
        StartCoroutine(StampRoutine());
    }

    private IEnumerator StampRoutine()
    {
        anyStamping = true;

        Vector3 above = stampPoint.position + Vector3.up * hoverHeight;
        yield return Move(transform.position, above, 0.25f);          // lift over the papers
        yield return Move(above, stampPoint.position, 0.08f);         // slam down, fast

        if (inkMark != null)
        {
            inkMark.SetActive(true);                                  // the mark appears at the moment of impact
            Juice.Punch(inkMark.transform, 0.3f, 0.2f);
        }

        if (DealMode.Instance != null) DealMode.Instance.Punch();   // the camera reacts to the impact

        yield return new WaitForSeconds(0.45f);                       // let the player see the mark

        onStamped.Invoke();                                           // now the deal actually happens

        transform.SetPositionAndRotation(restPos, restRot);           // stamp goes back to the tray

        yield return new WaitForSeconds(1f);                          // mark stays visible while the camera leaves
        if (inkMark != null) inkMark.SetActive(false);
        anyStamping = false;
    }

    // Slides the stamp from one point to another, easing in and out
    private IEnumerator Move(Vector3 from, Vector3 to, float duration)
    {
        for (float t = 0f; t < 1f; t += Time.deltaTime / duration)
        {
            transform.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
            yield return null;   // wait one frame
        }
        transform.position = to;
    }
}
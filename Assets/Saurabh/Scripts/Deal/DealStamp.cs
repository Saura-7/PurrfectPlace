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

    [Header("Approve stamp only")]
    [SerializeField] private bool isApprove;            // tick this on the green stamp
    [SerializeField] private Renderer[] greyParts;      // the coloured parts of the stamp
    [SerializeField] private Material greyMaterial;     // worn while approving is impossible

    private Material[] normalMaterials;                 // the colours to go back to
    private bool isGrey;

    // Why this stamp can't be used right now, or "" when it can
    public string BlockReason =>
        isApprove && ReceptionDesk.Instance != null ? ReceptionDesk.Instance.AcceptBlockReason : "";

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

        // sharedMaterial = the material asset itself, so we don't create copies of it
        normalMaterials = new Material[greyParts != null ? greyParts.Length : 0];
        for (int i = 0; i < normalMaterials.Length; i++) normalMaterials[i] = greyParts[i].sharedMaterial;
    }

    private void Update()
    {
        bool shouldBeGrey = BlockReason != "";
        if (shouldBeGrey == isGrey || greyMaterial == null) return;   // only swap when something changed

        isGrey = shouldBeGrey;
        for (int i = 0; i < normalMaterials.Length; i++)
            greyParts[i].sharedMaterial = isGrey ? greyMaterial : normalMaterials[i];
    }

    // Hooked up to the WorldSpaceUIButton's On Click event in the Inspector
    public void Stamp()
    {
        Debug.Log($"Stamp pressed. Deal mode open: {DealMode.IsOpen}, already stamping: {anyStamping}");
        if (anyStamping || !DealMode.IsOpen) return;
        if (CashRegister.Instance != null && CashRegister.Instance.IsWaiting) return;   // already approved
        if (ReceptionDesk.Instance == null || !ReceptionDesk.Instance.HasOpenDeal) return;   // nothing to stamp yet

        // A grey stamp says why, and nothing else happens: the deal stays on the desk
        if (BlockReason != "")
        {
            MessageUI.Notify($"Can't approve: {BlockReason}", ToastKind.Bad);
            AudioManager.Play(Sfx.PoliteNo);
            return;
        }

        StartCoroutine(StampRoutine());
    }

    private IEnumerator StampRoutine()
    {
        anyStamping = true;

        Vector3 above = stampPoint.position + Vector3.up * hoverHeight;
        yield return Move(transform.position, above, 0.25f);          // lift over the papers
        yield return Move(above, stampPoint.position, 0.08f);         // slam down, fast
        AudioManager.Play(Sfx.Thunk);                                 // heard at the moment of impact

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
using UnityEngine;
using UnityEngine.UI;

// Shows the circular fill around the crosshair while the player holds Q or E on a cat.
// It only READS CareSubsystem.HoldProgress, so CareSubsystem knows nothing about the UI.
public class HoldRing : MonoBehaviour
{
    [SerializeField] private CareSubsystem care;   // drag the player's CareSubsystem here
    [SerializeField] private Image ring;           // Image Type = Filled, Fill Method = Radial 360

    void Update()
    {
        if (care == null || ring == null) return;   // not wired up in this scene: do nothing instead of erroring every frame
        float p = care.HoldProgress;
        ring.fillAmount = p;       // 0 = empty, 1 = full circle
        ring.enabled = p > 0f;     // hidden whenever nothing is being held
    }
}
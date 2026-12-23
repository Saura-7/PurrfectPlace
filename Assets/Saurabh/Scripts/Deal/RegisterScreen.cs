using TMPro;
using UnityEngine;

public class RegisterScreen : MonoBehaviour
{
    [SerializeField] private CashRegister register;
    [SerializeField] private TextMeshProUGUI priceText;
    [SerializeField] private TextMeshProUGUI paidText;
    [SerializeField] private TextMeshProUGUI giveText;

    // Test numbers for now. The deal will supply real ones in the next step.
    [SerializeField] private int testPrice = 37;
    [SerializeField] private int testPaid = 50;

    private void OnEnable()  => register.Changed += Refresh;   // start listening
    private void OnDisable() => register.Changed -= Refresh;   // stop listening
    private void Start()     => Refresh();

    private void Refresh()
    {
        priceText.text = $"PRICE\n<size=180%>{testPrice}";
        paidText.text  = $"PAID\n<size=180%>{testPaid}";
        giveText.text  = $"GIVE\n<size=180%>{register.Giving} / {register.ChangeDue}";
    }
}
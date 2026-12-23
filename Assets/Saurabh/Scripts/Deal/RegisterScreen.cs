using TMPro;
using UnityEngine;

public class RegisterScreen : MonoBehaviour
{
    [SerializeField] private CashRegister register;
    [SerializeField] private TextMeshProUGUI priceText;
    [SerializeField] private TextMeshProUGUI paidText;
    [SerializeField] private TextMeshProUGUI giveText;
    private void OnEnable()  => register.Changed += Refresh;
    private void OnDisable() => register.Changed -= Refresh;
    private void Start()     => Refresh();

    private void Refresh()
    {
        if (!register.IsWaiting)   // nothing to pay: blank screen
        {
            priceText.text = paidText.text = giveText.text = "";
            return;                // stop here
        }

        priceText.text = $"PRICE\n<size=180%>{register.Price}";
        paidText.text  = $"PAID\n<size=180%>{register.Paid}";

        // Only a Giver hands over nothing, so Paid = 0 tells us who this is
        string label = register.Paid == 0 ? "GIVE" : "CHANGE";

        bool nothingOwed = register.ChangeDue == 0 && register.Giving == 0;
        string amount = nothingOwed ? "NONE" : $"{register.Giving} / {register.ChangeDue}";

        giveText.text = $"{label}\n<size=180%>{amount}";
    }
}
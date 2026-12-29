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

        // Only a Giver (or stray finder) hands over nothing, so Paid = 0 means the shop is paying
        bool buying = register.Paid == 0;

        priceText.text = $"PRICE\n<size=180%>{register.Price}";

        if (register.ForRent) paidText.text = "PAYING\n<size=180%>RENT";
        else paidText.text = buying ? "BUYING\n<size=180%>CAT" : $"PAID\n<size=180%>{register.Paid}";

        string label = buying ? "PAY" : "CHANGE";

        bool nothingOwed = register.ChangeDue == 0 && register.Giving == 0;
        string amount = nothingOwed ? "NONE" : $"{register.Giving} / {register.ChangeDue}";

        giveText.text = $"{label}\n<size=180%>{amount}";
    }
}
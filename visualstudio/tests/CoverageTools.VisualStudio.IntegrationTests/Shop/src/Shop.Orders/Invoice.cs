using System.Globalization;
using System.Text;

namespace Shop.Orders;

/// <summary>The text that goes with the parcel.</summary>
public static class Invoice
{
    public static string Print(Cart cart, Customer customer)
    {
        var text = new StringBuilder();
        text.AppendLine($"Invoice for {customer.Name}");
        foreach (var line in cart.Lines)
        {
            text.AppendLine($"{line.Quantity} x {line.Product}: {Money(line.Price * line.Quantity)}");
        }

        var discount = Discounts.For(customer, cart.Total);
        if (discount > 0)
        {
            text.AppendLine($"Discount: {Money(discount)}");
        }

        return text.AppendLine($"Total: {Money(cart.Total - discount)}").ToString();
    }

    private static string Money(decimal amount)
    {
        return amount.ToString("0.00", CultureInfo.InvariantCulture);
    }
}

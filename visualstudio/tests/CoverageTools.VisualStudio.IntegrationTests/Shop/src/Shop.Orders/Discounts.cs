namespace Shop.Orders;

/// <summary>What is taken off the price of an order.</summary>
public static class Discounts
{
    /// <summary>The discount that a customer has earned.</summary>
    public static decimal For(Customer customer, decimal total)
    {
        if (total < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(total));
        }

        var rate = customer.IsMember ? 0.10m : 0m;
        if (customer.Orders >= 10 && total > 100)
        {
            rate += 0.05m;
        }

        return Math.Round(total * rate, 2);
    }

    /// <summary>The discount of a coupon.</summary>
    public static decimal ForCoupon(string code, decimal total)
    {
        if (code == "WELCOME")
        {
            return total * 0.15m;
        }

        return code == "BLACKFRIDAY" ? total * 0.30m : 0m;
    }
}

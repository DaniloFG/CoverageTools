namespace Shop.Shipping;

/// <summary>What it costs to send a parcel.</summary>
public static class ShippingRates
{
    public static decimal For(decimal kilograms, bool isExpress)
    {
        if (kilograms <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(kilograms));
        }

        var rate = 4.50m + (kilograms * 1.20m);
        return isExpress ? rate * 2 : rate;
    }
}

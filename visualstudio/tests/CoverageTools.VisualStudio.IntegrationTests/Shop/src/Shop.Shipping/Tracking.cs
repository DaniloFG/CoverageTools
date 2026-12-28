namespace Shop.Shipping;

public enum ParcelState
{
    Packed,
    Sent,
    Delivered,
}

/// <summary>What a customer reads about a parcel.</summary>
public static class Tracking
{
    public static string Describe(ParcelState state, DateOnly day)
    {
        if (state == ParcelState.Packed)
        {
            return "We are packing your order.";
        }

        if (state == ParcelState.Sent)
        {
            return $"Your parcel arrives on {day:MMMM d}.";
        }

        return $"Delivered on {day:MMMM d}.";
    }
}

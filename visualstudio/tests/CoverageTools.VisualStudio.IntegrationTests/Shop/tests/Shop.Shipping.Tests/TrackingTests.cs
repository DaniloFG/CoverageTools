namespace Shop.Shipping.Tests;

[TestClass]
public class TrackingTests
{
    [TestMethod]
    public void Says_that_the_order_is_being_packed()
    {
        Assert.AreEqual("We are packing your order.", Tracking.Describe(ParcelState.Packed, new DateOnly(2026, 3, 14)));
    }
}

namespace Shop.Shipping.Tests;

[TestClass]
public class ShippingRatesTests
{
    [TestMethod]
    public void A_heavier_parcel_costs_more()
    {
        Assert.AreEqual(6.90m, ShippingRates.For(2m, isExpress: false));
    }

    [TestMethod]
    public void Express_costs_twice_as_much()
    {
        Assert.AreEqual(13.80m, ShippingRates.For(2m, isExpress: true));
    }
}

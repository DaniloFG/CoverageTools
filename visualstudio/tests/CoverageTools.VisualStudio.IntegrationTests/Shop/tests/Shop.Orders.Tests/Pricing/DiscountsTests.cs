using Xunit;

namespace Shop.Orders.Tests.Pricing;

public class DiscountsTests
{
    [Fact]
    public void Members_pay_less()
    {
        Assert.Equal(5m, Discounts.For(new Customer("Ada", IsMember: true), 50m));
    }

    [Fact]
    public void Loyal_members_pay_even_less()
    {
        Assert.Equal(30m, Discounts.For(new Customer("Grace", IsMember: true, Orders: 12), 200m));
    }

    [Fact]
    public void A_coupon_for_the_first_order()
    {
        Assert.Equal(15m, Discounts.ForCoupon("WELCOME", 100m));
    }
}

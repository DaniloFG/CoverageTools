using Xunit;

namespace Shop.Orders.Tests;

public class CartTests
{
    [Fact]
    public void Adds_up_its_lines()
    {
        var cart = new Cart();

        cart.Add("Tea", 3.50m, 2);
        cart.Add("Cup", 8m);

        Assert.Equal(15m, cart.Total);
    }

    [Fact]
    public void Forgets_a_product_that_is_removed()
    {
        var cart = new Cart();
        cart.Add("Tea", 3.50m);

        Assert.True(cart.Remove("Tea"));
        Assert.Empty(cart.Lines);
    }
}

using Xunit;

namespace Shop.Orders.Tests;

public class InvoiceTests
{
    [Fact]
    public void Lists_the_products_and_the_total()
    {
        var cart = new Cart();
        cart.Add("Tea", 3.50m, 2);

        var text = Invoice.Print(cart, new Customer("Ada"));

        Assert.Contains("2 x Tea: 7.00", text);
        Assert.Contains("Total: 7.00", text);
    }
}

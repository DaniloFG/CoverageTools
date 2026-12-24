namespace Shop.Orders;

/// <summary>What a customer is about to buy.</summary>
public sealed class Cart
{
    private readonly List<CartLine> lines = [];

    public IReadOnlyList<CartLine> Lines => lines;

    public decimal Total => lines.Sum(line => line.Price * line.Quantity);

    public void Add(string product, decimal price, int quantity = 1)
    {
        lines.Add(new CartLine(product, price, quantity));
    }

    public bool Remove(string product)
    {
        return lines.RemoveAll(line => line.Product == product) > 0;
    }
}

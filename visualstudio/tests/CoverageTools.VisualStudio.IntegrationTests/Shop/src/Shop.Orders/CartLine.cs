namespace Shop.Orders;

public sealed record CartLine(string Product, decimal Price, int Quantity);

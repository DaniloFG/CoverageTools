namespace Shop.Orders;

public sealed record Customer(string Name, bool IsMember = false, int Orders = 0);

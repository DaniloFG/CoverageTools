namespace Sample.Shapes;

public sealed record Square(double Side)
{
    public double Area => Side * Side;
}

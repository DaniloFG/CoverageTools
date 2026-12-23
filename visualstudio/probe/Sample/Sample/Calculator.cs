namespace Sample;

public static class Calculator
{
    public static int Add(int left, int right) => left + right;

    public static int Subtract(int left, int right) => left - right;

    public static string Describe(int value)
    {
        if (value < 0)
        {
            return "negative";
        }

        return value == 0 ? "zero" : "positive";
    }
}

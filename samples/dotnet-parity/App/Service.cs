using System.Text.RegularExpressions;
namespace App;

public partial class Service
{
    [GeneratedRegex("^[a-z]+(\\d{2,4})?$")]
    private static partial Regex Pattern();

    public string Name { get; set; } = "x";
    public int Age { get; init; }

    public bool Match(string s) => Pattern().IsMatch(s);

    public async Task<int> SumAsync(IEnumerable<int> xs, bool fail)
    {
        var t = 0;
        foreach (var x in xs) { await Task.Delay(1); t += x > 2 ? x : 0; }
        if (fail && t > 1 || t > 100) throw new InvalidOperationException();
        return t;
    }

    public IEnumerable<int> Evens(int n)
    {
        for (var i = 0; i < n; i++)
            if (i % 2 == 0) yield return i;
    }

    public int Lambdas(List<int> xs) => xs.Where(x => x > 1).Select(x => x * 2).Where(x => x > 1000 ? false : true).Sum(x => { return x; });

    public int Unused(int a) { return a switch { 1 => 2, 2 => 3, _ => 4 }; }

    public string Kind(int a)
    {
        switch (a)
        {
            case 1: return "a";
            case 2: return "b";
            case 3: return "c";
            default: return Name ?? "none";
        }
    }
    public class Inner<T> { public T? V { get; set; } public bool Has => V is not null && V.Equals(V); }
}
public record Person(string Name, int Age);

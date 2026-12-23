namespace App;
public partial class Service
{
    public int Plus(int a) { return a > 0 ? a : -a; }
    public int Never() => 1;
}

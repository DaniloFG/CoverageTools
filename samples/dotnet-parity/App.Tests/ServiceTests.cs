using App; using Xunit;
public class ServiceTests {
  [Fact] public async Task Sum() { Assert.Equal(3, await new Service().SumAsync(new[]{1,3}, false)); }
  [Fact] public void Ev() { Assert.Equal(2, new Service().Evens(4).Count()); }
  [Fact] public void La() { Assert.Equal(10, new Service().Lambdas(new(){1,2,3})); }
  [Fact] public void Ma() { Assert.True(new Service().Match("abc12")); }
  [Fact] public void K() { Assert.Equal("b", new Service().Kind(2)); Assert.Equal("x", new Service().Kind(9)); }
  [Fact] public void I() { Assert.True(new Service.Inner<string>{V="a"}.Has); Assert.Equal("n", new Person("n",1).Name); }
  [Fact] public void P() { Assert.Equal(1, new Service().Plus(1)); }
}

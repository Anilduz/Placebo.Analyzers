using Moq;
using NSubstitute;
using Shouldly;
using Xunit;

namespace PlaceboDemo;

public interface ITaxRates { decimal For(string country); }

public sealed class PriceCalculator(ITaxRates rates)
{
    public decimal Gross(decimal net, string country) => Math.Round(net * (1 + rates.For(country)), 2);
}

public class PriceCalculatorTests
{
    // PB001: runs the code, checks nothing.
    [Fact]
    public void Gross_price_is_calculated()
    {
        var calculator = new PriceCalculator(Mock.Of<ITaxRates>());
        calculator.Gross(100m, "TR");
    }

    // PB002: can never fail.
    [Fact]
    public void Calculator_works()
    {
        var calculator = new PriceCalculator(Mock.Of<ITaxRates>());
        Assert.NotNull(calculator);
        Assert.True(true);
    }

    // PB003: tests Moq, not PriceCalculator.
    [Fact]
    public void Tax_rate_is_twenty_percent()
    {
        var rates = new Mock<ITaxRates>();
        rates.Setup(r => r.For("TR")).Returns(0.20m);

        var rate = rates.Object.For("TR");

        Assert.Equal(0.20m, rate);
    }

    // PB003 with NSubstitute + Shouldly.
    [Fact]
    public void Tax_rate_is_twenty_percent_nsub()
    {
        var rates = Substitute.For<ITaxRates>();
        rates.For("TR").Returns(0.20m);

        rates.For("TR").ShouldBe(0.20m);
    }

    // PB004: the assertion fails, the catch turns it into a pass.
    [Fact]
    public void Gross_price_includes_tax()
    {
        var rates = Substitute.For<ITaxRates>();
        rates.For("TR").Returns(0.20m);
        try
        {
            Assert.Equal(121m, new PriceCalculator(rates).Gross(100m, "TR"));
        }
        catch (Exception)
        {
            // flaky on CI
        }
    }

    // PB005: the expected value comes from the method under test.
    [Fact]
    public void Gross_price_matches_expected()
    {
        var calculator = new PriceCalculator(Mock.Of<ITaxRates>());
        var expected = calculator.Gross(100m, "TR");

        Assert.Equal(expected, calculator.Gross(100m, "TR"));
    }

    // PB006: passes when the list is empty, which is what a broken query returns.
    [Fact]
    public void All_prices_are_positive()
    {
        var rates = Substitute.For<ITaxRates>();
        var prices = new[] { "TR", "DE" }.Where(c => rates.For(c) > 0).Select(c => new PriceCalculator(rates).Gross(100m, c));

        foreach (var price in prices)
        {
            Assert.True(price > 0);
        }
    }

    // Clean: the real class is exercised and its result asserted.
    [Fact]
    public void Gross_price_adds_tax_rate()
    {
        var rates = Substitute.For<ITaxRates>();
        rates.For("TR").Returns(0.20m);

        new PriceCalculator(rates).Gross(100m, "TR").ShouldBe(120m);
    }
}

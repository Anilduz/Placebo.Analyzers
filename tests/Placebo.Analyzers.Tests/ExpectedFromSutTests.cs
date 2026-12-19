using Xunit;

namespace Placebo.Analyzers.Tests;

public class ExpectedFromSutTests
{
    [Fact]
    public Task Expected_local_from_same_call_is_reported() => Verify.AnalyzerAsync("""
        using Xunit;
        using FluentAssertions;
        using Shouldly;
        public class Tests
        {
            [Fact]
            public void Tautology()
            {
                var sut = new Service(null!);
                var expected = sut.Calc(21);
                Assert.Equal({|PB005:expected|}, sut.Calc(21));

                var expectedTwice = Service.Twice(4);
                var actual = Service.Twice(4);
                actual.ShouldBe({|PB005:expectedTwice|});
                actual.Should().Be({|PB005:expectedTwice|});
            }
        }
        """);

    [Fact]
    public Task Same_call_on_both_sides_is_reported() => Verify.AnalyzerAsync("""
        using Xunit;
        public class Tests
        {
            [Fact]
            public void Tautology()
            {
                var sut = new Service(null!);
                Assert.Equal({|PB005:sut.Calc(2)|}, sut.Calc(2));
            }
        }
        """);

    [Fact]
    public Task Determinism_tests_and_real_expectations_are_fine() => Verify.AnalyzerAsync("""
        using Xunit;
        public class Tests
        {
            [Fact]
            public void Deterministic()
            {
                var sut = new Service(null!);
                var first = sut.Calc(2);
                var second = sut.Calc(2);
                Assert.Equal(first, second);

                var expected = sut.Calc(2) + 1;
                Assert.Equal(expected, sut.Calc(2) + 1);

                var expectedOther = Service.Twice(2);
                Assert.Equal(expectedOther, sut.Calc(2));

                Assert.Equal(System.Math.Max(1, 2), System.Math.Max(1, 2));
                Assert.Equal(sut.Calc(2), sut.Calc(3) - 2);
            }
        }
        """);
}

using Xunit;

namespace Placebo.Analyzers.Tests;

public class FixedAssertionTests
{
    [Fact]
    public Task Constant_assertions_are_reported() => Verify.AnalyzerAsync("""
        using Xunit;
        using FluentAssertions;
        using Shouldly;
        public class Tests
        {
            [Fact]
            public void Placebo()
            {
                {|PB002:Assert.True(true)|};
                {|PB002:Assert.True(true, "always")|};
                {|PB002:Assert.Equal(1, 1)|};
                {|PB002:Assert.NotNull(new Service(null!))|};
                {|PB002:true.Should()|}.BeTrue();
                {|PB002:"a".ShouldBe("a")|};
                {|PB002:NUnit.Framework.Assert.That(5, NUnit.Framework.Is.EqualTo(5))|};
            }
        }
        """);

    [Fact]
    public Task NotNull_on_a_freshly_created_local_is_reported() => Verify.AnalyzerAsync("""
        using Xunit;
        public class Tests
        {
            [Fact]
            public void Created()
            {
                var sut = new Service(null!);
                {|PB002:Assert.NotNull(sut)|};
                var maybe = new Service(null!);
                maybe = null;
                Assert.NotNull(maybe);
            }
        }
        """);

    [Fact]
    public Task Comparing_a_variable_with_itself_is_reported() => Verify.AnalyzerAsync("""
        using Xunit;
        public class Tests
        {
            [Fact]
            public void Self()
            {
                var result = new Service(null!).Doubled();
                {|PB002:Assert.Equal(result, result)|};
            }
        }
        """);

    [Fact]
    public Task Pinning_library_constants_is_not_reported() => Verify.AnalyzerAsync("""
        using Xunit;
        public enum Mode { Continue = 0, Stop = 2 }
        public static class Limits { public const int Max = 10; }
        public class Tests
        {
            [Fact]
            public void Contract()
            {
                Assert.Equal(2, (int)Mode.Stop);
                Assert.Equal(10, Limits.Max);
            }
        }
        """);

    [Fact]
    public Task Real_assertions_are_not_reported() => Verify.AnalyzerAsync("""
        using Xunit;
        using FluentAssertions;
        public class Tests
        {
            [Fact]
            public void Real()
            {
                var result = new Service(null!).Doubled();
                Assert.Equal(4, result);
                Assert.True(result > 0);
                result.Should().Be(4);
                Assert.NotNull(result.ToString());
            }
        }
        """);
}

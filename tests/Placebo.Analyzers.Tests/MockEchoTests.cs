using Xunit;

namespace Placebo.Analyzers.Tests;

public class MockEchoTests
{
    [Fact]
    public Task Moq_echo_is_reported() => Verify.AnalyzerAsync("""
        using Xunit;
        using Moq;
        public class Tests
        {
            [Fact]
            public void Echo()
            {
                var repo = new Mock<IRepo>();
                repo.Setup(r => r.Get()).Returns(42);
                var value = repo.Object.Get();
                Assert.Equal(42, {|PB003:value|});
            }
        }
        """);

    [Fact]
    public Task NSubstitute_and_fluent_echo_is_reported() => Verify.AnalyzerAsync("""
        using Xunit;
        using NSubstitute;
        using FluentAssertions;
        public class Tests
        {
            [Fact]
            public void Echo()
            {
                var repo = Substitute.For<IRepo>();
                repo.Get().Returns(42);
                {|PB003:repo.Get()|}.Should().Be(42);
                Assert.Equal("x", {|PB003:repo.Name|});
            }
        }
        """);

    [Fact]
    public Task Message_names_the_mock_variable() => Verify.AnalyzerAsync("""
        using Xunit;
        using NSubstitute;
        public class Tests
        {
            [Fact]
            public void Echo()
            {
                var rates = Substitute.For<IRepo>();
                Assert.Equal(1, {|#0:rates.Get()|});
            }
        }
        """,
        Verify.Diagnostic("PB003").WithLocation(0).WithArguments("rates.Get()", "rates"));

    [Fact]
    public Task Mock_object_alias_is_followed() => Verify.AnalyzerAsync("""
        using Xunit;
        using Moq;
        public class Tests
        {
            [Fact]
            public void Echo()
            {
                var mock = new Mock<IRepo>();
                var repo = mock.Object;
                var value = repo.Get();
                Assert.Equal(42, {|PB003:value|});
            }
        }
        """);

    [Fact]
    public Task Asserting_the_real_class_is_fine() => Verify.AnalyzerAsync("""
        using Xunit;
        using Moq;
        public class Tests
        {
            [Fact]
            public void Real()
            {
                var repo = new Mock<IRepo>();
                repo.Setup(r => r.Get()).Returns(21);
                var sut = new Service(repo.Object);
                Assert.Equal(42, sut.Doubled());
                repo.Verify(r => r.Get());
            }
        }
        """);
}

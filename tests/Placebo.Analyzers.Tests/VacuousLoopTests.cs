using Xunit;

namespace Placebo.Analyzers.Tests;

public class VacuousLoopTests
{
    [Fact]
    public Task Assertions_only_in_foreach_are_reported() => Verify.AnalyzerAsync("""
        using Xunit;
        public class Tests
        {
            [Fact]
            public void AllPositive()
            {
                var items = new Service(null!).Items();
                {|PB006:foreach|} (var item in items)
                {
                    Assert.True(item > 0);
                }
            }
        }
        """);

    [Fact]
    public Task Assert_All_alone_is_reported() => Verify.AnalyzerAsync("""
        using Xunit;
        public class Tests
        {
            [Fact]
            public void AllPositive()
            {
                {|PB006:Assert.All(new Service(null!).Items(), i => Assert.True(i > 0))|};
            }
        }
        """);

    [Fact]
    public Task Count_check_or_fixed_collection_is_fine() => Verify.AnalyzerAsync("""
        using Xunit;
        public class Tests
        {
            [Fact]
            public void WithCount()
            {
                var items = new Service(null!).Items();
                Assert.NotEmpty(items);
                foreach (var item in items) { Assert.True(item > 0); }
            }

            [Fact]
            public void FixedInputs()
            {
                foreach (var x in new[] { 1, 2, 3 }) { Assert.Equal(x * 2, Service.Twice(x)); }
                var inputs = new[] { 4, 5 };
                foreach (var x in inputs) { Assert.Equal(x * 2, Service.Twice(x)); }
                Assert.All(new[] { 1, 2 }, x => Assert.True(Service.Twice(x) > x));
            }

            [Fact]
            public void ForLoop()
            {
                for (var i = 0; i < 3; i++) { Assert.Equal(i * 2, Service.Twice(i)); }
            }
        }
        """);
}

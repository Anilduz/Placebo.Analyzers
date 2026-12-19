using Xunit;

namespace Placebo.Analyzers.Tests;

public class SwallowedFailureTests
{
    [Fact]
    public Task Catch_all_without_rethrow_is_reported() => Verify.AnalyzerAsync("""
        using Xunit;
        public class Tests
        {
            [Fact]
            public void Swallow()
            {
                try { Assert.Equal(4, new Service(null!).Doubled()); }
                {|PB004:catch|} (System.Exception) { }

                try { Assert.Equal(4, new Service(null!).Doubled()); }
                {|PB004:catch|} { }
            }
        }
        """);

    [Fact]
    public Task Catching_assertion_exception_is_reported() => Verify.AnalyzerAsync("""
        using Xunit;
        public class Tests
        {
            [Fact]
            public void Swallow()
            {
                try { Assert.Equal(4, new Service(null!).Doubled()); }
                {|PB004:catch|} (Xunit.Sdk.XunitException) { System.Console.WriteLine("flaky"); }
            }
        }
        """);

    [Fact]
    public Task Rethrow_assert_filter_or_specific_type_is_fine() => Verify.AnalyzerAsync("""
        using Xunit;
        public class Tests
        {
            [Fact]
            public void Fine()
            {
                try { Assert.Equal(4, new Service(null!).Doubled()); }
                catch (System.Exception) { throw; }

                try { new Service(null!).Doubled(); }
                catch (System.Exception ex) { Assert.Equal("boom", ex.Message); }

                try { Assert.Equal(4, new Service(null!).Doubled()); }
                catch (System.Exception ex) when (ex.Message == "known") { }

                try { Assert.Equal(4, new Service(null!).Doubled()); }
                catch (System.ArgumentException) { }
            }
        }
        """);

    [Fact]
    public Task Catch_outside_tests_is_ignored() => Verify.AnalyzerAsync("""
        public class Production
        {
            public void Run() { try { } catch { } }
        }
        """);
}

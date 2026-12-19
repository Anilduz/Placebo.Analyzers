using Xunit;

namespace Placebo.Analyzers.Tests;

public class NoAssertionTests
{
    [Fact]
    public Task Test_without_assertion_is_reported() => Verify.AnalyzerAsync("""
        using Xunit;
        public class Tests
        {
            [Fact]
            public void {|PB001:Creates_order|}()
            {
                var service = new Service(null!);
                service.Doubled();
            }
        }
        """);

    [Fact]
    public Task Theory_nunit_and_mstest_tests_are_recognised() => Verify.AnalyzerAsync("""
        public class Tests
        {
            [Xunit.Theory] public void {|PB001:A|}() { }
            [NUnit.Framework.Test] public void {|PB001:B|}() { }
            [Microsoft.VisualStudio.TestTools.UnitTesting.TestMethod] public void {|PB001:C|}() { }
            public void NotATest() { }
        }
        """);

    [Fact]
    public Task Assertions_from_common_libraries_count() => Verify.AnalyzerAsync("""
        using Xunit;
        using FluentAssertions;
        using Shouldly;
        using Moq;
        using NSubstitute;
        public class Tests
        {
            [Fact] public void XunitAssert() { Assert.Equal(4, new Service(null!).Doubled()); }
            [Fact] public void Fluent() { new Service(null!).Doubled().Should().Be(4); }
            [Fact] public void ShouldlyStyle() { new Service(null!).Doubled().ShouldBe(4); }
            [Fact] public void MoqVerify() { var m = new Mock<IRepo>(); new Service(m.Object).Doubled(); m.Verify(r => r.Get()); }
            [Fact] public void NSubReceived() { var s = Substitute.For<IRepo>(); new Service(s).Doubled(); s.Received().Get(); }
            [Fact] public void Throws() { Assert.Throws<System.Exception>(() => new Service(null!).Doubled()); }
            [Fact] public void ManualThrow() { if (new Service(null!).Doubled() != 4) throw new System.Exception("bad"); }
            [Microsoft.VisualStudio.TestTools.UnitTesting.TestMethod]
            [Microsoft.VisualStudio.TestTools.UnitTesting.ExpectedException(typeof(System.Exception))]
            public void Expected() { new Service(null!).Doubled(); }
        }
        """);

    [Fact]
    public Task Helper_that_asserts_counts() => Verify.AnalyzerAsync("""
        using Xunit;
        public class Tests
        {
            [Fact] public void UsesHelper() { CheckDoubled(new Service(null!)); }
            private static void CheckDoubled(Service s) { Assert.Equal(4, s.Doubled()); }
        }
        """);

    [Fact]
    public Task Declared_no_throw_and_skipped_tests_are_ignored() => Verify.AnalyzerAsync("""
        using Xunit;
        public class Tests
        {
            [Fact] public void Does_not_throw_when_valid() { new Service(null!).Doubled(); }
            [Fact] public void DoesNothingGivenPositiveValue() { new Service(null!).Doubled(); }
            [Fact] public void Validates_twice()
            {
                // should not throw
                new Service(null!).Doubled();
            }
            [Fact(Skip = "manual benchmark")] public void Benchmark() { new Service(null!).Doubled(); }
        }
        """);

    [Fact]
    public Task Verifier_helpers_count() => Verify.AnalyzerAsync("""
        public static class CSharpAnalyzerVerifier { public static void VerifyAnalyzer(string s) { } }
        public class Tests
        {
            [Xunit.Fact] public void Analyzer() { CSharpAnalyzerVerifier.VerifyAnalyzer("class C { }"); }
        }
        """);

    [Fact]
    public Task Custom_assertion_methods_from_editorconfig_count() => Verify.AnalyzerAsync("""
        using Xunit;
        public static class Approvals { public static void Approve(object o) { } }
        public class Tests
        {
            [Fact] public void Approved() { Approvals.Approve(new Service(null!).Doubled()); }
        }
        """,
        "placebo.assertion_methods = Approve*");
}

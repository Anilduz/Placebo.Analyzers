using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

namespace Placebo.Analyzers.Tests;

internal static class Verify
{
    /// <summary>
    /// Minimal stand-ins for xUnit, NUnit, MSTest, FluentAssertions, Shouldly, Moq and NSubstitute.
    /// The analyzer matches by namespace and type name, so stubs keep the tests fast and offline.
    /// </summary>
    public const string Stubs = """
        namespace Xunit
        {
            public class FactAttribute : System.Attribute { public string? Skip { get; set; } }
            public class TheoryAttribute : FactAttribute { }
            public static class Assert
            {
                public static void True(bool condition, string? userMessage = null) { }
                public static void False(bool condition) { }
                public static void Equal<T>(T expected, T actual) { }
                public static void NotNull(object? value) { }
                public static void Null(object? value) { }
                public static T Throws<T>(System.Action action) where T : System.Exception => default!;
                public static void All<T>(System.Collections.Generic.IEnumerable<T> collection, System.Action<T> action) { }
                public static void NotEmpty(System.Collections.IEnumerable collection) { }
            }
        }
        namespace Xunit.Sdk { public class XunitException : System.Exception { } }
        namespace NUnit.Framework
        {
            public class TestAttribute : System.Attribute { }
            public static class Is { public static object EqualTo(object o) => o; public static object True => true; }
            public static class Assert { public static void That(object actual, object constraint) { } }
        }
        namespace Microsoft.VisualStudio.TestTools.UnitTesting
        {
            public class TestMethodAttribute : System.Attribute { }
            public class ExpectedExceptionAttribute : System.Attribute { public ExpectedExceptionAttribute(System.Type t) { } }
            public static class Assert { public static void AreEqual(object expected, object actual) { } public static void IsTrue(bool c) { } }
        }
        namespace FluentAssertions
        {
            public class ObjectAssertions { public void Be(object expected) { } public void BeTrue() { } }
            public static class AssertionExtensions { public static ObjectAssertions Should(this object value) => new ObjectAssertions(); }
        }
        namespace Shouldly
        {
            public static class ShouldBeExtensions { public static void ShouldBe<T>(this T actual, T expected) { } }
        }
        namespace Moq
        {
            public class Mock<T> where T : class
            {
                public T Object => default!;
                public ISetup Setup(System.Func<T, object> e) => default!;
                public void Verify(System.Action<T> e) { }
            }
            public interface ISetup { void Returns(object value); }
            public static class Mock { public static T Of<T>() where T : class => default!; }
        }
        namespace NSubstitute
        {
            public static class Substitute { public static T For<T>() where T : class => default!; }
            public static class SubstituteExtensions
            {
                public static T Received<T>(this T sub) => sub;
                public static void Returns<T>(this T value, T returnThis) { }
            }
        }
        public interface IRepo { int Get(); string Name { get; } }
        public class Service
        {
            private readonly IRepo _repo;
            public Service(IRepo repo) => _repo = repo;
            public int Doubled() => _repo.Get() * 2;
            public int Calc(int x) => x * 2;
            public static int Twice(int x) => x * 2;
            public System.Collections.Generic.List<int> Items() => new();
        }
        """;

    public static async Task AnalyzerAsync(string source, params DiagnosticResult[] expected) =>
        await AnalyzerAsync(source, editorConfig: null, expected);

    public static async Task AnalyzerAsync(string source, string? editorConfig, params DiagnosticResult[] expected)
    {
        var test = new CSharpAnalyzerTest<PlaceboAnalyzer, DefaultVerifier>
        {
            ReferenceAssemblies = ReferenceAssemblies.Net.Net80,
        };
        test.TestState.Sources.Add(source);
        test.TestState.Sources.Add(("Stubs.cs", Stubs));
        if (editorConfig is not null)
        {
            test.TestState.AnalyzerConfigFiles.Add(("/.editorconfig", "root = true\n[*]\n" + editorConfig));
        }

        test.ExpectedDiagnostics.AddRange(expected);
        await test.RunAsync();
    }

    public static DiagnosticResult Diagnostic(string id) => new DiagnosticResult(id, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning);
}

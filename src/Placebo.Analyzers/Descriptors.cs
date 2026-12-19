using Microsoft.CodeAnalysis;

namespace Placebo.Analyzers;

internal static class Descriptors
{
    private const string Category = "Testing";
    private const string HelpBase = "https://github.com/Anilduz/Placebo.Analyzers/blob/main/docs/rules/";

    public static readonly DiagnosticDescriptor NoAssertion = new(
        "PB001",
        "Test never asserts anything",
        "Test '{0}' has no assertion, so it passes whatever the code under test does",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A test without an assertion, mock verification, expected exception or throw only proves that the code did not crash. Add an assertion on the observable result.",
        helpLinkUri: HelpBase + "PB001.md");

    public static readonly DiagnosticDescriptor FixedAssertion = new(
        "PB002",
        "Assertion cannot fail",
        "'{0}' can never fail, because every value it checks is fixed when the test is written",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Assert.True(true), Assert.Equal(1, 1), Assert.Equal(x, x), Assert.NotNull(new Foo()) and true.Should().BeTrue() can never fail. Assert on a value produced by the code under test.",
        helpLinkUri: HelpBase + "PB002.md");

    public static readonly DiagnosticDescriptor MockEcho = new(
        "PB003",
        "Assertion checks a value that came straight from a mock",
        "'{0}' comes straight from the mock '{1}', so the test checks the mock setup, not your code",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Setting up mock.Get() to return 42 and then asserting that mock.Get() returns 42 tests the mocking library. Pass the mock to the real class under test and assert on that class's result.",
        helpLinkUri: HelpBase + "PB003.md");

    public static readonly DiagnosticDescriptor SwallowedFailure = new(
        "PB004",
        "Catch block swallows test failures",
        "This catch block swallows '{0}' without rethrowing or asserting, so a failure inside the try block cannot fail the test",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Assertion libraries report failures by throwing. A catch-all that neither rethrows nor asserts turns every failure in the try block into a pass. Use Assert.Throws / Should().Throw() for expected exceptions.",
        helpLinkUri: HelpBase + "PB004.md");

    public static readonly DiagnosticDescriptor ExpectedFromSut = new(
        "PB005",
        "Expected value is computed by the code under test",
        "'{0}' is computed with '{1}', the same call that produces the actual value, so the test compares the code with itself",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "var expected = sut.Calculate(x); Assert.Equal(expected, sut.Calculate(x)) passes whatever Calculate returns. Write the expected value down, or compute it independently.",
        helpLinkUri: HelpBase + "PB005.md");

    public static readonly DiagnosticDescriptor VacuousLoop = new(
        "PB006",
        "Assertions only run inside a loop",
        "Every assertion in '{0}' runs once per item of '{1}'. If that collection is empty, the test passes without checking anything.",
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A foreach over the result, or Assert.All, passes vacuously when the result is empty, which is exactly what a broken query returns. Assert the count (Assert.NotEmpty, Assert.Equal(3, items.Count)) before or instead of the loop.",
        helpLinkUri: HelpBase + "PB006.md");
}

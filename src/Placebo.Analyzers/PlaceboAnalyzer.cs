using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Placebo.Analyzers;

/// <summary>Finds tests that pass no matter what the code under test does.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PlaceboAnalyzer : DiagnosticAnalyzer
{
    internal const string ExtraAssertionsKey = "placebo.assertion_methods";

    // Test names that say "this only checks that nothing throws". Matched after removing '_' and lower-casing.
    private static readonly string[] NoThrowNameMarkers =
    {
        "notthrow", "nothrow", "doesntthrow", "shouldntthrow", "noexception", "doesnothing", "donothing",
        "doesntbreak", "shouldntbreak", "doesnotbreak", "shouldnotbreak", "doesnotcrash", "doesntcrash", "nocrash",
    };

    private static readonly Regex NoThrowComment = new(
        @"(should|does|must|will)\s*(not|n't)\s+(throw|crash|break)|no\s+exception|doesn't\s+throw",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly ImmutableHashSet<string> TestAttributeNames = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "FactAttribute", "TheoryAttribute",                                  // xUnit
        "TestAttribute", "TestCaseAttribute", "TestCaseSourceAttribute",     // NUnit, TUnit
        "TestMethodAttribute", "DataTestMethodAttribute");                    // MSTest

    private static readonly string[] TestNamespaces =
    {
        "Xunit", "NUnit.Framework", "Microsoft.VisualStudio.TestTools.UnitTesting", "TUnit",
    };

    private static readonly ImmutableHashSet<string> MessageParameters = ImmutableHashSet.Create(
        StringComparer.OrdinalIgnoreCase,
        "message", "userMessage", "because", "becauseArgs", "format", "args", "parameters",
        "customMessage", "comparer", "precision", "tolerance", "delta", "messageArgs", "reason");

    private static readonly ImmutableHashSet<string> CatchAllTypes = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "Exception", "Object", "XunitException", "AssertionException", "AssertFailedException",
        "AssertActualExpectedException", "AssertionFailedException");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Descriptors.NoAssertion, Descriptors.FixedAssertion, Descriptors.MockEcho, Descriptors.SwallowedFailure,
        Descriptors.ExpectedFromSut, Descriptors.VacuousLoop);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeMethod, SyntaxKind.MethodDeclaration);
    }

    private static void AnalyzeMethod(SyntaxNodeAnalysisContext ctx)
    {
        var syntax = (MethodDeclarationSyntax)ctx.Node;
        if (syntax.Body is null && syntax.ExpressionBody is null)
        {
            return;
        }

        if (ctx.SemanticModel.GetDeclaredSymbol(syntax, ctx.CancellationToken) is not IMethodSymbol method || !IsTest(method) || IsSkipped(method))
        {
            return;
        }

        if (ctx.SemanticModel.GetOperation(syntax, ctx.CancellationToken) is not { } root)
        {
            return;
        }

        var extra = ReadExtraAssertions(ctx);
        var operations = root.Descendants().ToList();
        var mocks = new MockTracker(operations);

        var hasAssertion = HasExpectedExceptionAttribute(method);
        var assertions = new List<IInvocationOperation>();
        foreach (var op in operations)
        {
            switch (op)
            {
                case IThrowOperation:
                    hasAssertion = true;
                    break;

                case IInvocationOperation invocation when IsAssertion(invocation.TargetMethod, extra):
                    hasAssertion = true;
                    CheckFixed(ctx, invocation, mocks);
                    CheckEcho(ctx, invocation, mocks);
                    CheckExpectedFromSut(ctx, invocation, mocks);
                    assertions.Add(invocation);
                    break;

                case IInvocationOperation invocation when !hasAssertion && CallsHelperThatAsserts(ctx, invocation, extra):
                    hasAssertion = true;
                    break;

                case ITryOperation tryOperation:
                    CheckSwallowed(ctx, tryOperation, extra);
                    break;
            }
        }

        if (!hasAssertion && !IsDeclaredNoThrowTest(syntax))
        {
            ctx.ReportDiagnostic(Diagnostic.Create(Descriptors.NoAssertion, syntax.Identifier.GetLocation(), method.Name));
        }

        if (!HasExpectedExceptionAttribute(method) && !operations.Any(o => o is IThrowOperation))
        {
            CheckVacuousLoop(ctx, method, assertions);
        }
    }

    private static bool IsTest(IMethodSymbol method)
    {
        foreach (var attribute in method.GetAttributes())
        {
            for (var type = attribute.AttributeClass; type is not null; type = type.BaseType)
            {
                if (TestAttributeNames.Contains(type.Name) && IsInTestNamespace(type))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsSkipped(IMethodSymbol method) =>
        method.GetAttributes().Any(a =>
            a.AttributeClass?.Name is "IgnoreAttribute" or "SkipAttribute" ||
            a.NamedArguments.Any(n => n.Key == "Skip" && n.Value.Value is string { Length: > 0 }));

    /// <summary>
    /// "Does_not_throw_when_valid" or a "// should not throw" comment: the author chose a no-throw test on purpose.
    /// </summary>
    private static bool IsDeclaredNoThrowTest(MethodDeclarationSyntax syntax)
    {
        var name = syntax.Identifier.ValueText.Replace("_", string.Empty).ToLowerInvariant();
        if (NoThrowNameMarkers.Any(name.Contains))
        {
            return true;
        }

        return syntax.DescendantTrivia().Any(t =>
            (t.IsKind(SyntaxKind.SingleLineCommentTrivia) || t.IsKind(SyntaxKind.MultiLineCommentTrivia)) &&
            NoThrowComment.IsMatch(t.ToString()));
    }

    private static bool IsInTestNamespace(INamedTypeSymbol type)
    {
        var ns = type.ContainingNamespace?.ToDisplayString() ?? string.Empty;
        return TestNamespaces.Any(t => ns == t || ns.StartsWith(t + ".", StringComparison.Ordinal));
    }

    private static bool HasExpectedExceptionAttribute(IMethodSymbol method) =>
        method.GetAttributes().Any(a => a.AttributeClass?.Name is "ExpectedExceptionAttribute" or "ExpectedExceptionBaseAttribute");

    private static ImmutableArray<string> ReadExtraAssertions(SyntaxNodeAnalysisContext ctx)
    {
        var options = ctx.Options.AnalyzerConfigOptionsProvider.GetOptions(ctx.Node.SyntaxTree);
        if (!options.TryGetValue(ExtraAssertionsKey, out var raw) || string.IsNullOrWhiteSpace(raw))
        {
            return ImmutableArray<string>.Empty;
        }

        return raw.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToImmutableArray();
    }

    internal static bool IsAssertion(IMethodSymbol method, ImmutableArray<string> extra)
    {
        var name = method.Name;
        var type = method.ContainingType;
        var typeName = type?.Name ?? string.Empty;
        var ns = type?.ContainingNamespace?.ToDisplayString() ?? string.Empty;

        if (typeName.EndsWith("Assert", StringComparison.Ordinal) ||
            typeName.EndsWith("Asserts", StringComparison.Ordinal) ||
            typeName.EndsWith("Verifier", StringComparison.Ordinal) ||
            typeName == "Verify")
        {
            return true;
        }

        if (StartsWithAny(ns, "FluentAssertions", "AwesomeAssertions", "Shouldly", "NFluent", "VerifyTests", "VerifyXunit", "VerifyNUnit", "VerifyMSTest", "VerifyTUnit"))
        {
            return true;
        }

        if (name.StartsWith("Assert", StringComparison.Ordinal) || name.StartsWith("Should", StringComparison.Ordinal))
        {
            return true;
        }

        if (ns.StartsWith("Moq", StringComparison.Ordinal) && name.StartsWith("Verify", StringComparison.Ordinal))
        {
            return true;
        }

        if (ns.StartsWith("NSubstitute", StringComparison.Ordinal) && (name.StartsWith("Received", StringComparison.Ordinal) || name.StartsWith("DidNotReceive", StringComparison.Ordinal)))
        {
            return true;
        }

        if (ns.StartsWith("FakeItEasy", StringComparison.Ordinal) && (name.StartsWith("MustHaveHappened", StringComparison.Ordinal) || name.StartsWith("MustNotHaveHappened", StringComparison.Ordinal)))
        {
            return true;
        }

        foreach (var pattern in extra)
        {
            if (Matches(name, pattern) || Matches(typeName + "." + name, pattern))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Matches(string value, string pattern) =>
        pattern.EndsWith("*", StringComparison.Ordinal)
            ? value.StartsWith(pattern.Substring(0, pattern.Length - 1), StringComparison.Ordinal)
            : string.Equals(value, pattern, StringComparison.Ordinal);

    private static bool StartsWithAny(string value, params string[] prefixes) =>
        prefixes.Any(p => value == p || value.StartsWith(p + ".", StringComparison.Ordinal));

    /// <summary>Looks one level into helper methods declared in the same file, e.g. AssertValidOrder(order).</summary>
    private static bool CallsHelperThatAsserts(SyntaxNodeAnalysisContext ctx, IInvocationOperation invocation, ImmutableArray<string> extra)
    {
        foreach (var reference in invocation.TargetMethod.DeclaringSyntaxReferences)
        {
            if (reference.SyntaxTree != ctx.Node.SyntaxTree)
            {
                if (SyntacticallyAsserts(reference.GetSyntax(ctx.CancellationToken)))
                {
                    return true;
                }

                continue;
            }

            var helper = reference.GetSyntax(ctx.CancellationToken);
            if (helper == ctx.Node || ctx.SemanticModel.GetOperation(helper, ctx.CancellationToken) is not { } body)
            {
                continue;
            }

            if (body.Descendants().Any(o => o is IThrowOperation || (o is IInvocationOperation i && IsAssertion(i.TargetMethod, extra))))
            {
                return true;
            }
        }

        return false;
    }

    private static bool SyntacticallyAsserts(SyntaxNode node) =>
        node.DescendantNodes().Any(n =>
            n is ThrowStatementSyntax or ThrowExpressionSyntax ||
            (n is InvocationExpressionSyntax inv && inv.Expression.ToString() is var text &&
             (text.Contains("Assert") || text.Contains(".Should") || text.Contains("Verify") || text.Contains("Received"))));

    private static IOperation Unwrap(IOperation operation)
    {
        while (true)
        {
            switch (operation)
            {
                case IConversionOperation conversion:
                    operation = conversion.Operand;
                    continue;
                case IArgumentOperation argument:
                    operation = argument.Value;
                    continue;
                case IAwaitOperation awaited:
                    operation = awaited.Operation;
                    continue;
                case IParenthesizedOperation parenthesized:
                    operation = parenthesized.Operand;
                    continue;
                default:
                    return operation;
            }
        }
    }

    private static IEnumerable<IArgumentOperation> SubjectArguments(IInvocationOperation invocation) =>
        invocation.Arguments.Where(a =>
            a.ArgumentKind != ArgumentKind.DefaultValue &&
            (a.Parameter is null || !MessageParameters.Contains(a.Parameter.Name)));

    private static bool IsFixed(IOperation operation)
    {
        var value = Unwrap(operation);
        if (value.ConstantValue.HasValue)
        {
            // Literals written in the test are fixed. Constants and enum members from the code under test are not:
            // Assert.Equal(2, (int)CascadeMode.Stop) pins a public contract.
            return !value.DescendantsAndSelf().Any(o => o is IFieldReferenceOperation or ILocalReferenceOperation);
        }

        return value switch
        {
            ITypeOfOperation => true,
            IDefaultValueOperation => true,
            // NUnit constraints: Is.EqualTo(5), Is.True
            IInvocationOperation { Instance: null } inv when inv.TargetMethod.ContainingType?.Name is "Is" or "Has" or "Does" =>
                SubjectArguments(inv).All(a => IsFixed(a.Value)),
            IPropertyReferenceOperation { Instance: null } prop when prop.Property.ContainingType?.Name is "Is" or "Has" or "Does" => true,
            _ => false,
        };
    }

    private static void CheckFixed(SyntaxNodeAnalysisContext ctx, IInvocationOperation invocation, MockTracker mocks)
    {
        var method = invocation.TargetMethod;
        var subjects = SubjectArguments(invocation).ToList();
        if (subjects.Count == 0)
        {
            return;
        }

        var report = false;

        if (method.IsExtensionMethod || invocation.Instance is null && method.Parameters.Length > 0 && method.Parameters[0].IsThis)
        {
            // value.Should()..., value.ShouldBe(x): judge the receiver and the expected values together.
            report = method.Name.StartsWith("Should", StringComparison.Ordinal) && subjects.All(a => IsFixed(a.Value));
        }
        else if (invocation.Instance is null &&
                 method.ContainingType?.Name.EndsWith("Assert", StringComparison.Ordinal) == true)
        {
            // Only classic comparison asserts (Assert, ClassicAssert, CollectionAssert...). Snapshot and
            // custom verifiers legitimately take literals.
            if (subjects.All(a => IsFixed(a.Value)))
            {
                report = true;
            }
            else if (method.Name.IndexOf("NotNull", StringComparison.Ordinal) >= 0 &&
                     subjects.Count == 1 &&
                     mocks.IsFreshlyCreated(subjects[0].Value))
            {
                report = true;
            }
            else if (subjects.Count >= 2 && IsSameReference(subjects[0].Value, subjects[1].Value))
            {
                report = true;
            }
        }

        if (report)
        {
            ctx.ReportDiagnostic(Diagnostic.Create(Descriptors.FixedAssertion, invocation.Syntax.GetLocation(), Shorten(invocation.Syntax)));
        }
    }

    private static bool IsSameReference(IOperation left, IOperation right)
    {
        var l = Unwrap(left);
        var r = Unwrap(right);
        if (l is not (ILocalReferenceOperation or IParameterReferenceOperation or IFieldReferenceOperation or IPropertyReferenceOperation) ||
            r is not (ILocalReferenceOperation or IParameterReferenceOperation or IFieldReferenceOperation or IPropertyReferenceOperation))
        {
            return false;
        }

        return SyntaxFactory.AreEquivalent(l.Syntax, r.Syntax);
    }

    private static void CheckEcho(SyntaxNodeAnalysisContext ctx, IInvocationOperation invocation, MockTracker mocks)
    {
        var method = invocation.TargetMethod;
        if (method.ContainingType?.ContainingNamespace?.ToDisplayString() is { } ns &&
            (ns.StartsWith("Moq", StringComparison.Ordinal) || ns.StartsWith("NSubstitute", StringComparison.Ordinal) || ns.StartsWith("FakeItEasy", StringComparison.Ordinal)))
        {
            return; // mock verification APIs legitimately take the mock as argument
        }

        foreach (var argument in SubjectArguments(invocation))
        {
            if (mocks.EchoSource(argument.Value) is { } source)
            {
                ctx.ReportDiagnostic(Diagnostic.Create(
                    Descriptors.MockEcho,
                    argument.Syntax.GetLocation(),
                    Shorten(argument.Syntax),
                    source));
                return;
            }
        }
    }

    private static readonly ImmutableHashSet<string> EqualityAssertions = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "Equal", "StrictEqual", "Equivalent", "AreEqual", "Same", "AreSame", "Be", "BeEquivalentTo", "ShouldBe", "ShouldBeEquivalentTo", "IsEqualTo", "EqualTo");

    private static void CheckExpectedFromSut(SyntaxNodeAnalysisContext ctx, IInvocationOperation invocation, MockTracker mocks)
    {
        IOperation? expected = null, actual = null;
        var method = invocation.TargetMethod;

        if (!EqualityAssertions.Contains(method.Name))
        {
            return;
        }

        var subjects = SubjectArguments(invocation).ToList();
        if (method.IsExtensionMethod && method.Name.StartsWith("Should", StringComparison.Ordinal) && subjects.Count >= 2)
        {
            (actual, expected) = (subjects[0].Value, subjects[1].Value); // actual.ShouldBe(expected)
        }
        else if (invocation.Instance is { } assertions && subjects.Count >= 1 &&
                 Unwrap(assertions) is IInvocationOperation { TargetMethod.Name: "Should" } should && should.Arguments.Length >= 1)
        {
            (actual, expected) = (should.Arguments[0].Value, subjects[0].Value); // actual.Should().Be(expected)
        }
        else if (invocation.Instance is null && subjects.Count >= 2)
        {
            var e = subjects.FirstOrDefault(a => a.Parameter?.Name.StartsWith("expected", StringComparison.OrdinalIgnoreCase) == true) ?? subjects[0];
            var a = subjects.FirstOrDefault(x => x.Parameter?.Name.StartsWith("actual", StringComparison.OrdinalIgnoreCase) == true) ?? subjects[1];
            (expected, actual) = (e.Value, a.Value);
        }

        if (expected is null || actual is null)
        {
            return;
        }

        // Only an expectation that is *named* as one: `var first = h.Hash(x); var second = h.Hash(x)` is a valid determinism test.
        var expectedLocal = Unwrap(expected) as ILocalReferenceOperation;
        var expectedIsNamed = expectedLocal is not null && expectedLocal.Local.Name.StartsWith("expected", StringComparison.OrdinalIgnoreCase);
        var directPair = Unwrap(expected) is IInvocationOperation && Unwrap(actual) is IInvocationOperation;
        if (!expectedIsNamed && !directPair)
        {
            return;
        }

        var left = mocks.SourceCall(expected);
        var right = mocks.SourceCall(actual);
        if (left is null || right is null || !SymbolEqualityComparer.Default.Equals(left.TargetMethod, right.TargetMethod))
        {
            return;
        }

        if (left.TargetMethod.ContainingType?.ContainingNamespace?.ToDisplayString() is { } ns &&
            (ns == "System" || ns.StartsWith("System.", StringComparison.Ordinal)))
        {
            return; // Math.Round(...) on both sides is a different pattern
        }

        var sameArguments = left.Arguments.Length == right.Arguments.Length &&
                            left.Arguments.Zip(right.Arguments, (x, y) => SyntaxFactory.AreEquivalent(Unwrap(x.Value).Syntax, Unwrap(y.Value).Syntax)).All(b => b);
        if (!sameArguments)
        {
            return;
        }

        ctx.ReportDiagnostic(Diagnostic.Create(
            Descriptors.ExpectedFromSut,
            expected.Syntax.GetLocation(),
            Shorten(expected.Syntax),
            left.TargetMethod.ContainingType?.Name + "." + left.TargetMethod.Name));
    }

    private static void CheckVacuousLoop(SyntaxNodeAnalysisContext ctx, IMethodSymbol method, List<IInvocationOperation> assertions)
    {
        if (assertions.Count == 0)
        {
            return;
        }

        IOperation? firstContainer = null;
        foreach (var assertion in assertions)
        {
            var container = VacuousContainer(assertion);
            if (container is null)
            {
                return; // at least one assertion always runs
            }

            firstContainer ??= container;
        }

        var (location, collection) = firstContainer switch
        {
            IForEachLoopOperation loop => (((CommonForEachStatementSyntax)loop.Syntax).ForEachKeyword.GetLocation(), loop.Collection),
            IInvocationOperation all => (all.Syntax.GetLocation(), all.Arguments[0].Value),
            _ => (firstContainer!.Syntax.GetLocation(), firstContainer),
        };

        ctx.ReportDiagnostic(Diagnostic.Create(Descriptors.VacuousLoop, location, method.Name, Shorten(Unwrap(collection).Syntax)));
    }

    /// <summary>The foreach or Assert.All that guards this assertion, unless it iterates a collection written in the test.</summary>
    private static IOperation? VacuousContainer(IInvocationOperation assertion)
    {
        if (IsAllAssertion(assertion))
        {
            return IsFixedCollection(assertion.Arguments[0].Value) ? null : assertion;
        }

        for (IOperation? current = assertion, parent = assertion.Parent; parent is not null; current = parent, parent = parent.Parent)
        {
            switch (parent)
            {
                case IForEachLoopOperation loop when current == loop.Body:
                    return IsFixedCollection(loop.Collection) ? null : loop;
                case IInvocationOperation outer when IsAllAssertion(outer):
                    return IsFixedCollection(outer.Arguments[0].Value) ? null : outer;
                case ILoopOperation:
                    return null; // for/while with explicit bounds: not our concern
            }
        }

        return null;
    }

    private static bool IsAllAssertion(IInvocationOperation invocation) =>
        invocation.Instance is null &&
        invocation.Arguments.Length >= 2 &&
        invocation.TargetMethod.ContainingType?.Name.EndsWith("Assert", StringComparison.Ordinal) == true &&
        invocation.TargetMethod.Name is "All" or "AllItemsAreNotNull" or "AllItemsAreInstancesOfType" or "AllItemsAreUnique";

    private static bool IsFixedCollection(IOperation operation) =>
        Unwrap(operation) switch
        {
            IArrayCreationOperation { Initializer.ElementValues.Length: > 0 } => true,
            ICollectionExpressionOperation { Elements.Length: > 0 } => true,
            IObjectCreationOperation { Initializer: { Initializers.Length: > 0 } } => true,
            ILocalReferenceOperation local => local.Local.DeclaringSyntaxReferences.Any(r =>
                r.GetSyntax() is Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax { Initializer.Value: { } init } &&
                init is ArrayCreationExpressionSyntax { Initializer.Expressions.Count: > 0 }
                    or ImplicitArrayCreationExpressionSyntax
                    or CollectionExpressionSyntax { Elements.Count: > 0 }
                    or ObjectCreationExpressionSyntax { Initializer.Expressions.Count: > 0 }),
            _ => false,
        };

    private static void CheckSwallowed(SyntaxNodeAnalysisContext ctx, ITryOperation tryOperation, ImmutableArray<string> extra)
    {
        foreach (var handler in tryOperation.Catches)
        {
            if (handler.Filter is not null || !CatchAllTypes.Contains(handler.ExceptionType?.Name ?? "Object"))
            {
                continue;
            }

            var handled = handler.Handler.Descendants().Any(o =>
                o is IThrowOperation ||
                (o is IInvocationOperation i && IsAssertion(i.TargetMethod, extra)));

            if (!handled && handler.Syntax is CatchClauseSyntax clause)
            {
                ctx.ReportDiagnostic(Diagnostic.Create(
                    Descriptors.SwallowedFailure,
                    clause.CatchKeyword.GetLocation(),
                    handler.ExceptionType?.Name ?? "Exception"));
            }
        }
    }

    private static string Shorten(SyntaxNode node)
    {
        var text = node.ToString().Replace("\r", " ").Replace("\n", " ");
        return text.Length <= 80 ? text : text.Substring(0, 77) + "...";
    }

    /// <summary>Tracks which locals hold mocks and which values were read straight off a mock.</summary>
    private sealed class MockTracker
    {
        private readonly Dictionary<ILocalSymbol, string> _mockLocals = new(SymbolEqualityComparer.Default);
        private readonly Dictionary<ILocalSymbol, string> _echoLocals = new(SymbolEqualityComparer.Default);
        private readonly Dictionary<ILocalSymbol, int> _assignments = new(SymbolEqualityComparer.Default);
        private readonly HashSet<ILocalSymbol> _createdLocals = new(SymbolEqualityComparer.Default);

        public MockTracker(IReadOnlyList<IOperation> operations)
        {
            foreach (var op in operations)
            {
                if (op is IVariableDeclaratorOperation { Initializer: { } init } d)
                {
                    _assignments[d.Symbol] = _assignments.TryGetValue(d.Symbol, out var n) ? n + 1 : 1;
                    if (Unwrap(init.Value) is IInvocationOperation produced)
                    {
                        _callLocals[d.Symbol] = produced;
                    }

                    if (IsCreation(init.Value))
                    {
                        _createdLocals.Add(d.Symbol);
                    }
                }
                else if (op is ISimpleAssignmentOperation { Target: ILocalReferenceOperation t })
                {
                    _assignments[t.Local] = _assignments.TryGetValue(t.Local, out var n) ? n + 1 : 1;
                }
            }

            // Two passes so `var m = new Mock<T>(); var o = m.Object; var r = o.Get();` resolves in order.
            for (var pass = 0; pass < 2; pass++)
            {
                foreach (var op in operations)
                {
                    switch (op)
                    {
                        case IVariableDeclaratorOperation { Initializer: { } init } declarator:
                            Track(declarator.Symbol, init.Value);
                            break;
                        case ISimpleAssignmentOperation { Target: ILocalReferenceOperation target } assignment:
                            Track(target.Local, assignment.Value);
                            break;
                    }
                }
            }
        }

        private readonly Dictionary<ILocalSymbol, IInvocationOperation> _callLocals = new(SymbolEqualityComparer.Default);

        /// <summary>The invocation that produced this value: the call itself, or the single initializer of a local.</summary>
        public IInvocationOperation? SourceCall(IOperation operation)
        {
            var value = Unwrap(operation);
            if (value is IInvocationOperation call)
            {
                return call;
            }

            return value is ILocalReferenceOperation local &&
                   _assignments.TryGetValue(local.Local, out var count) && count == 1 &&
                   _callLocals.TryGetValue(local.Local, out var source)
                ? source
                : null;
        }

        private static bool IsCreation(IOperation operation) =>
            Unwrap(operation) is IObjectCreationOperation or IArrayCreationOperation or IAnonymousObjectCreationOperation;

        /// <summary>True for `new Foo()` or a local that was only ever assigned `new Foo()`.</summary>
        public bool IsFreshlyCreated(IOperation operation)
        {
            var value = Unwrap(operation);
            return IsCreation(value) ||
                   (value is ILocalReferenceOperation local &&
                    _createdLocals.Contains(local.Local) &&
                    _assignments.TryGetValue(local.Local, out var count) && count == 1);
        }

        private void Track(ILocalSymbol local, IOperation value)
        {
            if (MockSource(value) is { } mock)
            {
                // Name the mock after the variable when it was created by a factory (Substitute.For, Mock.Of, A.Fake).
                _mockLocals[local] = Unwrap(value) is IInvocationOperation ? local.Name : mock;
            }
            else if (EchoSource(value) is { } echo)
            {
                _echoLocals[local] = echo;
            }
        }

        /// <summary>Name of the mock when <paramref name="operation"/> evaluates to a mock object.</summary>
        public string? MockSource(IOperation operation)
        {
            var value = Unwrap(operation);
            switch (value)
            {
                case ILocalReferenceOperation local when _mockLocals.TryGetValue(local.Local, out var name):
                    return name;

                // Moq: mock.Object
                case IPropertyReferenceOperation { Property.Name: "Object" } prop when IsMoqMock(prop.Property.ContainingType):
                    return prop.Instance?.Syntax.ToString() ?? "mock";

                // NSubstitute: Substitute.For<T>(), Moq: Mock.Of<T>(), FakeItEasy: A.Fake<T>()
                case IInvocationOperation { Instance: null } inv when IsMockFactory(inv.TargetMethod):
                    return inv.Syntax.ToString();

                default:
                    return null;
            }
        }

        /// <summary>Name of the mock when <paramref name="operation"/> is a value read straight from a mock.</summary>
        public string? EchoSource(IOperation operation)
        {
            var value = Unwrap(operation);
            switch (value)
            {
                case ILocalReferenceOperation local when _echoLocals.TryGetValue(local.Local, out var name):
                    return name;
                case IInvocationOperation { Instance: { } instance } when MockSource(instance) is { } mock:
                    return mock;
                case IPropertyReferenceOperation { Instance: { } instance } prop when prop.Property.Name != "Object" && MockSource(instance) is { } mock:
                    return mock;
                default:
                    return null;
            }
        }

        private static bool IsMoqMock(INamedTypeSymbol? type)
        {
            for (; type is not null; type = type.BaseType)
            {
                if (type.Name == "Mock" && type.ContainingNamespace?.ToDisplayString() == "Moq")
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsMockFactory(IMethodSymbol method)
        {
            var type = method.ContainingType?.Name;
            var ns = method.ContainingType?.ContainingNamespace?.ToDisplayString();
            return (ns, type, method.Name) switch
            {
                ("NSubstitute", "Substitute", "For" or "ForPartsOf") => true,
                ("Moq", "Mock", "Of") => true,
                ("FakeItEasy", "A", "Fake") => true,
                _ => false,
            };
        }
    }
}

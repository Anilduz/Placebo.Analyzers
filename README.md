<p align="center"><img src="https://raw.githubusercontent.com/Anilduz/Placebo.Analyzers/main/assets/placebo.png" width="120" alt="Placebo logo"></p>

# Placebo.Analyzers

Roslyn analyzers that catch **placebo tests**: tests that stay green no matter what the code under test does.

**Documentation:** [docs.anilduz.com/placebo](https://docs.anilduz.com/placebo/)

AI coding agents told to "make the tests pass" are good at producing these. The test looks real, coverage goes up, and nothing is verified. Mutation testing finds them eventually, but slowly. Placebo finds the common shapes at compile time, in the IDE and in CI.

| Rule | What it catches |
|------|-----------------|
| [PB001](docs/rules/PB001.md) | A test with no assertion at all |
| [PB002](docs/rules/PB002.md) | An assertion that cannot fail: `Assert.True(true)`, `Assert.Equal(x, x)`, `Assert.NotNull(new Foo())` |
| [PB003](docs/rules/PB003.md) | Asserting the value a mock was told to return, instead of the class under test |
| [PB004](docs/rules/PB004.md) | A `catch (Exception) { }` that swallows assertion failures |
| [PB005](docs/rules/PB005.md) | The expected value is computed by the method under test: `var expected = sut.Calc(2); Assert.Equal(expected, sut.Calc(2))` |
| [PB006](docs/rules/PB006.md) | Every assertion sits in a `foreach` or `Assert.All` over a result, so an empty result passes |

Works with **xUnit** (v2 and v3), **NUnit**, **MSTest** and **TUnit**; **FluentAssertions**, **AwesomeAssertions**, **Shouldly** and **Verify**; **Moq**, **NSubstitute** and **FakeItEasy**.

## Install

```bash
dotnet add package Placebo.Analyzers
```

Add it to test projects only. It has no runtime footprint.

## Example

```csharp
[Fact]
public void Tax_rate_is_twenty_percent()
{
    var rates = new Mock<ITaxRates>();
    rates.Setup(r => r.For("TR")).Returns(0.20m);

    var rate = rates.Object.For("TR");

    Assert.Equal(0.20m, rate);
    // warning PB003: 'rate' comes straight from the mock 'rates', so the test checks the mock setup, not your code
}
```

[`samples/PlaceboDemo`](samples/PlaceboDemo/PriceCalculatorTests.cs) has one test per rule (two for PB002 and PB003) plus one clean test. CI builds it and expects exactly those 8 warnings.

## False positives

Placebo was run against the test suites of [FluentValidation](https://github.com/FluentValidation/FluentValidation) (843 tests) and [GuardClauses](https://github.com/ardalis/GuardClauses). The first run flagged intentional "does not throw" tests, a skipped benchmark and an enum-value contract test. Those patterns are now excluded. With PB001 to PB005 both suites come back clean. PB006 reports one test in FluentValidation, `All_languages_should_be_loaded`, which asserts only inside a loop over a reflection query. That is a real gap: if the query ever returns nothing, the test still passes. The rules that keep it quiet:

- Skipped tests are ignored.
- Tests whose name says they only check for "no exception" (`Does_not_throw_when_valid`, `DoesNothingGivenZero`), or that carry a `// should not throw` comment, are not reported by PB001.
- Constants and enum members from your own code are not "fixed values" for PB002.
- A helper that asserts counts as an assertion. Register your own with `.editorconfig`:

```ini
[*.cs]
placebo.assertion_methods = Approve*, MyChecks.Ensure*
```

Change severity like any analyzer, for example to fail CI:

```ini
[*.cs]
dotnet_diagnostic.PB001.severity = error
dotnet_diagnostic.PB003.severity = error
```

## Build

```bash
dotnet test Placebo.Analyzers.slnx
dotnet build samples/PlaceboDemo   # shows the warnings
```

## Türkçe

Türkçe özet ve kurulum: [docs.anilduz.com/placebo/turkce.html](https://docs.anilduz.com/placebo/turkce.html)

**Placebo.Analyzers**, kod ne yaparsa yapsın yeşil kalan "plasebo" testleri derleme anında yakalayan bir Roslyn analyzer paketidir. AI kod ajanlarına "testleri geçir" dendiğinde sık ortaya çıkan altı kalıbı bulur:

- **PB001:** Hiç assertion içermeyen test.
- **PB002:** Asla başarısız olamayacak assertion (`Assert.True(true)`, `Assert.Equal(x, x)`, `Assert.NotNull(new Foo())`).
- **PB003:** Mock'a döndürmesi söylenen değeri yine mock'tan okuyup doğrulayan test. Burada test edilen sınıf hiç devreye girmez.
- **PB004:** Assertion hatasını yutan `catch (Exception) { }` bloğu.
- **PB005:** Beklenen değeri test edilen metodun kendisinden hesaplayan test (`var expected = sut.Calc(2); Assert.Equal(expected, sut.Calc(2))`).
- **PB006:** Assertion'ları yalnızca bir `foreach` ya da `Assert.All` içinde olan test. Liste boş gelirse hiçbir şey doğrulanmadan geçer.

xUnit, NUnit, MSTest ve TUnit ile; Moq, NSubstitute ve FakeItEasy ile çalışır. Kurmak için `dotnet add package Placebo.Analyzers` yeterli. Kendi assertion yardımcılarını `.editorconfig` dosyasında `placebo.assertion_methods` ile tanımlayabilirsin.

## License

MIT

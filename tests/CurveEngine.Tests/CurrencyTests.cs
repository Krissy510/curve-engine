using CurveEngine.Live;

namespace CurveEngine.Tests;

public class CurrencyTests
{
    [TestCase("USD")]
    [TestCase("usd")]
    [TestCase(" Usd ")]
    public void Parse_upper_cases_and_trims(string text)
    {
        Assert.That(Currency.Parse(text), Is.EqualTo(Currency.USD));
        Assert.That(Currency.Parse(text).Code, Is.EqualTo("USD"));
    }

    [Test]
    public void Parse_gives_each_supported_currency_and_they_are_different()
    {
        var parsed = new[] { "USD", "EUR", "JPY", "GBP" }.Select(Currency.Parse).ToArray();

        Assert.That(parsed, Is.EqualTo(Currency.All));
        Assert.That(parsed.Distinct().Count(), Is.EqualTo(4));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("CHF")]
    [TestCase("US")]
    [TestCase("USDX")]
    public void Parse_refuses_blank_or_unknown_names(string? text)
    {
        Assert.That(() => Currency.Parse(text!), Throws.InstanceOf<ArgumentException>());
        Assert.That(Currency.TryParse(text, out var currency), Is.False);
        Assert.That(currency, Is.EqualTo(default(Currency)));
    }

    [Test]
    public void TryParse_accepts_a_supported_name()
    {
        Assert.That(Currency.TryParse("jpy", out var currency), Is.True);
        Assert.That(currency, Is.EqualTo(Currency.JPY));
    }

    [Test]
    public void The_default_value_is_not_a_supported_currency()
    {
        Assert.That(Currency.All, Does.Not.Contain(default(Currency)));
        Assert.That(default(Currency).ToString(), Is.EqualTo(""));
    }

    [Test]
    public void ToString_is_the_code()
    {
        Assert.That(Currency.EUR.ToString(), Is.EqualTo("EUR"));
    }
}

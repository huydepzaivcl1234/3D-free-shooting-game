#if UNITY_INCLUDE_TESTS
using MiningSimulator.Ores;
using NUnit.Framework;

public sealed class GameplayNumberFormatterTests
{
    [TestCase(1.549854968f, true, "1,54")]
    [TestCase(1.549854968f, false, "1.54")]
    [TestCase(1.5499998f, true, "1,54")]
    [TestCase(1.55f, true, "1,55")]
    [TestCase(1.54f, true, "1,54")]
    [TestCase(0.9999f, true, "0,99")]
    [TestCase(-1.549854968f, true, "-1,54")]
    [TestCase(-0.001f, true, "0")]
    [TestCase(1.5f, true, "1,5")]
    [TestCase(2f, true, "2")]
    public void TruncatesAndUsesGameLanguage(float value, bool vietnamese, string expected)
    {
        Assert.That(GameplayNumberFormatter.Format(value, vietnamese), Is.EqualTo(expected));
    }

    [TestCase(0.009f, true, "<0,01")]
    [TestCase(0.009f, false, "<0.01")]
    [TestCase(.01f, true, "0,01")]
    [TestCase(0f, true, "0")]
    public void SmallPositiveDamageDoesNotLookLikeZero(float value, bool vietnamese, string expected)
    {
        Assert.That(GameplayNumberFormatter.Format(value, vietnamese, showTiny: true), Is.EqualTo(expected));
    }

    [TestCase(999.99f, true, "999,99")]
    [TestCase(999.999f, true, "999,99")]
    [TestCase(1000f, true, "1k")]
    [TestCase(1234.99f, true, "1,23k")]
    [TestCase(999999f, true, "999,99k")]
    [TestCase(1000000f, true, "1m")]
    [TestCase(1250000f, false, "1.25m")]
    [TestCase(-1250000000f, true, "-1,25b")]
    [TestCase(1000000000000f, true, "1t")]
    [TestCase(1e15f, true, "1qa")]
    [TestCase(1e18f, true, "1qi")]
    [TestCase(1e21f, true, "1sx")]
    [TestCase(1e24f, true, "1sp")]
    [TestCase(1e27f, true, "1oc")]
    [TestCase(1e30f, true, "1no")]
    [TestCase(1e33f, true, "1dc")]
    [TestCase(1e36f, true, "1ud")]
    [TestCase(float.MaxValue, true, "340,28ud")]
    [TestCase(0.0001f, true, "<0,01")]
    public void CompactCombatValuesCutDecimalsWithoutJumpingTiers(float value, bool vietnamese, string expected)
    {
        Assert.That(GameplayNumberFormatter.FormatCompact(value, vietnamese, showTiny: true), Is.EqualTo(expected));
    }

    [TestCase(999999999999999999L, "999,99qa")]
    [TestCase(1000000000000000000L, "1qi")]
    [TestCase(long.MaxValue, "9,22qi")]
    [TestCase(long.MinValue, "-9,22qi")]
    public void WalletIntegersKeepTheirExactTier(long value, string expected)
    {
        Assert.That(GameplayNumberFormatter.FormatCompact(value, true), Is.EqualTo(expected));
    }

    [TestCase(1.549854968d, "1,54")]
    [TestCase(1e39, "1e39")]
    [TestCase(double.MaxValue, "179,76e306")]
    public void TotalDamageFormatsBeyondTheLongAndFloatLimits(double value, string expected)
    {
        Assert.That(GameplayNumberFormatter.FormatCompact(value, vietnamese: true, showTiny: true), Is.EqualTo(expected));
    }

    [TestCase(1.549854968d, 1000f, true, false, "1,54 / 1k")]
    [TestCase(1234567.89d, 10000000f, false, false, "1.23m / 10m")]
    [TestCase(10000000d, 10000000f, true, false, "10m / 10m")]
    [TestCase(.009d, 1500f, true, false, "<0,01 / 1,5k")]
    [TestCase(0d, 1000f, false, false, "0 / 1k")]
    [TestCase(1.54f, 50f, true, true, "1,54 / 50")]
    public void HealthPairsUseCompactTruncatedValues(double current, float maximum,
        bool vietnamese, bool singlePrecision, string expected)
    {
        System.Span<char> buffer = stackalloc char[64];
        Assert.That(GameplayNumberFormatter.TryFormatHealthPair(current, maximum, buffer,
            out int length, vietnamese, singlePrecision), Is.True);
        Assert.That(buffer.Slice(0, length).ToString(), Is.EqualTo(expected));
    }

    [Test] public void LargestFiniteDamageStillUsesFixedNotation()
    {
        string text = GameplayNumberFormatter.Format(float.MaxValue, false, showTiny: true);
        Assert.That(text, Does.Match("^[0-9]{39}$"));
    }
}
#endif

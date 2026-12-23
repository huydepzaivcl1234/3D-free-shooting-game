namespace MiningSimulator.Ores
{
    /// <summary>Formats gold and gems with the same compact notation as combat.</summary>
    public static class MiningMoneyFormatter
    {
        public static string Format(float amount)
        {
            if (float.IsPositiveInfinity(amount)) amount = float.MaxValue;
            else if (float.IsNegativeInfinity(amount)) amount = -float.MaxValue;
            return GameplayNumberFormatter.FormatCompact(amount);
        }

        public static string Format(int amount) => Format((long)amount);

        public static string Format(long amount) =>
            GameplayNumberFormatter.FormatCompact(amount, MiningLocalization.CurrentLanguage == MiningLanguage.Vietnamese);
    }
}

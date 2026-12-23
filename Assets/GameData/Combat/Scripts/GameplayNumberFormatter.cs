using System;
using System.Globalization;

namespace MiningSimulator.Ores
{
    /// <summary>Truncates player-facing numbers without changing gameplay precision.</summary>
    public static class GameplayNumberFormatter
    {
        private static readonly NumberFormatInfo Vietnamese = new() { NumberDecimalSeparator = "," };
        private static readonly string[] Suffixes =
            { "", "k", "m", "b", "t", "qa", "qi", "sx", "sp", "oc", "no", "dc", "ud" };

        // Literal powers avoid drift at exact suffix boundaries in the double run-total counter.
        private static readonly double[] PowersOfThousand =
        {
            1d, 1e3d, 1e6d, 1e9d, 1e12d, 1e15d, 1e18d, 1e21d, 1e24d,
            1e27d, 1e30d, 1e33d, 1e36d, 1e39d, 1e42d, 1e45d, 1e48d, 1e51d,
            1e54d, 1e57d, 1e60d, 1e63d, 1e66d, 1e69d, 1e72d, 1e75d, 1e78d,
            1e81d, 1e84d, 1e87d, 1e90d, 1e93d, 1e96d, 1e99d, 1e102d, 1e105d,
            1e108d, 1e111d, 1e114d, 1e117d, 1e120d, 1e123d, 1e126d, 1e129d, 1e132d,
            1e135d, 1e138d, 1e141d, 1e144d, 1e147d, 1e150d, 1e153d, 1e156d, 1e159d,
            1e162d, 1e165d, 1e168d, 1e171d, 1e174d, 1e177d, 1e180d, 1e183d, 1e186d,
            1e189d, 1e192d, 1e195d, 1e198d, 1e201d, 1e204d, 1e207d, 1e210d, 1e213d,
            1e216d, 1e219d, 1e222d, 1e225d, 1e228d, 1e231d, 1e234d, 1e237d, 1e240d,
            1e243d, 1e246d, 1e249d, 1e252d, 1e255d, 1e258d, 1e261d, 1e264d, 1e267d,
            1e270d, 1e273d, 1e276d, 1e279d, 1e282d, 1e285d, 1e288d, 1e291d, 1e294d,
            1e297d, 1e300d, 1e303d, 1e306d
        };

        private static bool UseVietnamese => MiningLocalization.CurrentLanguage == MiningLanguage.Vietnamese;
        private static NumberFormatInfo DisplayCulture(bool vietnamese) =>
            vietnamese ? Vietnamese : CultureInfo.InvariantCulture.NumberFormat;

        public static string Format(float value) => Format(value, UseVietnamese);

        internal static string FormatDamage(float value) =>
            FormatCompact(value, UseVietnamese, showTiny: true);

        public static string FormatHealth(float value) => FormatCompact(value, UseVietnamese, showTiny: true);

        public static string FormatHealthPair(float current, float maximum)
        {
            Span<char> buffer = stackalloc char[64];
            return TryFormatHealthPair(current, maximum, buffer, out int length, UseVietnamese)
                ? buffer.Slice(0, length).ToString() : string.Empty;
        }

        public static bool TryFormatHealthPair(double current, float maximum, Span<char> buffer,
            out int length, bool vietnamese, bool singlePrecision = true)
        {
            length = 0;
            const string separator = " / ";
            if (!TryFormatCore(current, buffer, out int first, vietnamese, showTiny: true,
                    compact: true, singlePrecision: singlePrecision) ||
                !separator.AsSpan().TryCopyTo(buffer.Slice(first))) return false;
            int start = first + separator.Length;
            if (!TryFormat(maximum, buffer.Slice(start), out int second, vietnamese,
                    showTiny: true, compact: true)) return false;
            length = start + second;
            return true;
        }

        public static string FormatCompact(float value) => FormatCompact(value, UseVietnamese);

        public static string FormatCompact(float value, bool vietnamese, bool showTiny = false) =>
            FormatFloat(value, vietnamese, showTiny, compact: true);

        public static string Format(float value, bool vietnamese, bool showTiny = false) =>
            FormatFloat(value, vietnamese, showTiny, compact: false);

        private static string FormatFloat(float value, bool vietnamese, bool showTiny, bool compact)
        {
            Span<char> buffer = stackalloc char[48];
            return TryFormat(value, buffer, out int length, vietnamese, showTiny, compact)
                ? buffer.Slice(0, length).ToString() : "0";
        }

        public static string FormatCompact(double value, bool vietnamese, bool showTiny = false)
        {
            Span<char> buffer = stackalloc char[48];
            return TryFormatCompact(value, buffer, out int length, vietnamese, showTiny)
                ? buffer.Slice(0, length).ToString() : "0";
        }

        public static string FormatCompact(long value, bool vietnamese)
        {
            // Keep exact wallet integers below a suffix boundary, even past double's integer precision.
            decimal amount = value;
            decimal divisor = 1m;
            int tier = 0;
            while (Math.Abs(amount) >= divisor * 1000m)
            {
                divisor *= 1000m;
                tier++;
            }

            decimal display = Math.Truncate(amount * 100m / divisor) / 100m;
            return display.ToString("0.##", DisplayCulture(vietnamese)) + Suffixes[tier];
        }

        internal static bool TryFormat(float value, Span<char> buffer, out int length,
            bool vietnamese, bool showTiny = false, bool compact = false) =>
            TryFormatCore(value, buffer, out length, vietnamese, showTiny, compact, singlePrecision: true);

        internal static bool TryFormatCompact(double value, Span<char> buffer, out int length,
            bool vietnamese, bool showTiny = false) =>
            TryFormatCore(value, buffer, out length, vietnamese, showTiny, compact: true, singlePrecision: false);

        private static bool TryFormatCore(double value, Span<char> buffer, out int length, bool vietnamese,
            bool showTiny, bool compact, bool singlePrecision)
        {
            if (!double.IsFinite(value)) value = 0d;
            double min = singlePrecision ? .01f : .01d;
            if (showTiny && value > 0d && value < min)
            {
                ReadOnlySpan<char> minimum = vietnamese ? "<0,01" : "<0.01";
                length = minimum.TryCopyTo(buffer) ? minimum.Length : 0;
                return length != 0;
            }

            int tier = 0;
            double divisor = 1d;
            if (compact)
            {
                double magnitude = Math.Abs(value);
                while (tier + 1 < PowersOfThousand.Length)
                {
                    double next = PowersOfThousand[tier + 1];
                    if (magnitude < (singlePrecision ? (float)next : next)) break;
                    tier++;
                }
                divisor = PowersOfThousand[tier];
            }

            double scaled = value / divisor * 100d;
            double nearest = Math.Round(scaled);
            // Preserve exact display boundaries such as 1.54f and 1,250,000f.
            double restored = (nearest / 100d) * divisor;
            bool exact = singlePrecision ? (float)restored == (float)value : restored == value;
            double cents = exact ? nearest : Math.Truncate(scaled);
            if (compact && Math.Abs(cents) >= 100000d) cents = Math.Sign(cents) * 99999d;
            double display = cents == 0d ? 0d : cents / 100d;
            if (!display.TryFormat(buffer, out length, "0.##", DisplayCulture(vietnamese))) return false;

            if (tier < Suffixes.Length)
            {
                ReadOnlySpan<char> tail = Suffixes[tier];
                if (!tail.TryCopyTo(buffer.Slice(length))) { length = 0; return false; }
                length += tail.Length;
                return true;
            }

            // Further thousands use an engineering exponent instead of inventing extra suffix names.
            if (length == buffer.Length) { length = 0; return false; }
            buffer[length++] = 'e';
            if (!(tier * 3).TryFormat(buffer.Slice(length), out int exponentDigits, default,
                CultureInfo.InvariantCulture)) { length = 0; return false; }
            length += exponentDigits;
            return true;
        }
    }
}

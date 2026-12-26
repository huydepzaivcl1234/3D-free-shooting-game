using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>Authoring only. Never parse the truncated, localized in-game display back into an asset.</summary>
internal static class EnemyStatNumber
{
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    // Match GameplayNumberFormatter's named powers of 1000, including its largest Single tier.
    static readonly string[] Suffixes = { "", "k", "m", "b", "t", "qa", "qi", "sx", "sp", "oc", "no", "dc", "ud" };
    static readonly Regex Token = new Regex(@"\A([+-]?)([0-9]*)(?:([.,])([0-9]*))?(?:[eE]([+-]?[0-9]+))?([a-zA-Z]*)\z",
        RegexOptions.CultureInvariant);

    static string ExactText(SerializedProperty prop)
    {
        switch (prop.numericType)
        {
            case SerializedPropertyNumericType.Int32: return prop.intValue.ToString(Invariant);
            case SerializedPropertyNumericType.Int64: return prop.longValue.ToString(Invariant);
            case SerializedPropertyNumericType.Float: return prop.floatValue.ToString("R", Invariant);
            case SerializedPropertyNumericType.Double: return prop.doubleValue.ToString("R", Invariant);
            default: return "";
        }
    }

    public static string FullText(SerializedProperty prop)
    {
        string raw = ExactText(prop);
        return Split(raw, out string c, out int power) ? DecimalText(c, power) : raw;
    }

    public static string EditText(SerializedProperty prop)
    {
        string raw = ExactText(prop);
        if (!Split(raw, out string c, out int power)) return raw;
        if (c == "0") return c;
        int magnitude = c.TrimStart('-').Length + power - 1;
        if (magnitude < -6 || magnitude >= 3 * Suffixes.Length)
            return DecimalText(c, power - magnitude) + "e" + magnitude.ToString(Invariant);
        int tier = Math.Max(0, magnitude / 3);
        // Shift the round-tripping decimal digits, rather than divide and round a float.
        return DecimalText(c, power - 3 * tier) + Suffixes[tier];
    }

    static string DecimalText(string coefficient, int power)
    {
        bool negative = coefficient[0] == '-';
        string digits = negative ? coefficient.Substring(1) : coefficient;
        int point = digits.Length + power;
        string number = point <= 0 ? "0." + new string('0', -point) + digits
            : point >= digits.Length ? digits + new string('0', point - digits.Length)
            : digits.Insert(point, ".");
        return negative ? "-" + number : number;
    }

    // Canonical decimal coefficient and exponent also let us validate integers without a lossy float conversion.
    static bool Split(string input, out string coefficient, out int exponent)
    {
        coefficient = ""; exponent = 0;
        if (input == null || input.Length > 128) return false;
        var m = Token.Match(input.Trim());
        if (!m.Success) return false;
        string whole = m.Groups[2].Value, fraction = m.Groups[4].Value, unit = m.Groups[6].Value;
        if (whole.Length + fraction.Length == 0) return false;
        // "1,000" has two common meanings: ask for ungrouped input, rather than guessing.
        if (m.Groups[3].Value == "," && unit.Length == 0 && whole != "0" && fraction.Length == 3)
            return false;
        int tier = Array.IndexOf(Suffixes, unit.ToLowerInvariant());
        if (tier < 0) return false;
        if (m.Groups[5].Success && (!int.TryParse(m.Groups[5].Value, NumberStyles.AllowLeadingSign, Invariant, out exponent)
            || exponent < -1000 || exponent > 1000)) return false;
        string digits = (whole + fraction).TrimStart('0');
        if (digits.Length == 0) { coefficient = "0"; exponent = 0; return true; }
        coefficient = digits.TrimEnd('0');
        exponent += 3 * tier - fraction.Length + digits.Length - coefficient.Length;
        if (m.Groups[1].Value == "-") coefficient = "-" + coefficient;
        return true;
    }

    static FieldInfo FieldOf(SerializedProperty prop)
    {
        Type type = prop.serializedObject.targetObject.GetType();
        FieldInfo result = null;
        string[] parts = prop.propertyPath.Split('.');
        for (int i = 0; i < parts.Length; ++i)
        {
            if (parts[i] == "Array" && i + 1 < parts.Length && parts[i + 1].StartsWith("data[", StringComparison.Ordinal))
            {
                if (type.IsArray) type = type.GetElementType();
                else if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)) type = type.GetGenericArguments()[0];
                else return null;
                ++i; continue;
            }
            result = null;
            for (Type t = type; t != null && result == null; t = t.BaseType)
                result = t.GetField(parts[i], BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (result == null) return null;
            type = result.FieldType;
        }
        return result;
    }

    public static bool TryAssign(SerializedProperty prop, string input, out string error)
    {
        error = "Nhập số không tách hàng nghìn, ví dụ 1000, 1k hoặc 1,5m.";
        if (prop == null || !Split(input, out string c, out int power)) return false;
        long integer = 0;
        double value;
        var kind = prop.numericType;
        if (kind == SerializedPropertyNumericType.Int32 || kind == SerializedPropertyNumericType.Int64)
        {
            error = "Giá trị phải là số nguyên trong giới hạn của trường.";
            if (power < 0 || power > 18 || c.TrimStart('-').Length + power > 19 ||
                !long.TryParse(c + new string('0', power), NumberStyles.AllowLeadingSign, Invariant, out integer) ||
                (kind == SerializedPropertyNumericType.Int32 && (integer < int.MinValue || integer > int.MaxValue))) return false;
            value = integer;
        }
        else if (kind == SerializedPropertyNumericType.Float || kind == SerializedPropertyNumericType.Double)
        {
            error = "Giá trị nằm ngoài giới hạn số của trường.";
            string scientific = c + "E" + power.ToString(Invariant);
            string stored;
            if (kind == SerializedPropertyNumericType.Float)
            {
                if (!float.TryParse(scientific, NumberStyles.Float, Invariant, out float f) ||
                    !float.IsFinite(f) || (f == 0 && c != "0")) return false;
                value = f; stored = f.ToString("R", Invariant);
            }
            else
            {
                if (!double.TryParse(scientific, NumberStyles.Float, Invariant, out value) ||
                    !double.IsFinite(value) || (value == 0 && c != "0")) return false;
                stored = value.ToString("R", Invariant);
            }
            // Refuse inputs such as 16777217 health that Single rounds to a different displayed value.
            if (!Split(stored, out string dc, out int dp) || dc != c || dp != power)
            {
                error = "Trường này không lưu đủ chữ số. Giá trị gần nhất: " + stored + ".";
                return false;
            }
        }
        else { error = "Kiểu dữ liệu này không hỗ trợ viết tắt."; return false; }

        FieldInfo field = FieldOf(prop);
        var min = field?.GetCustomAttribute<MinAttribute>();
        var range = field?.GetCustomAttribute<RangeAttribute>();
        if (min != null && value < min.min) { error = "Giá trị tối thiểu: " + min.min.ToString("R", Invariant) + "."; return false; }
        if (range != null && (value < range.min || value > range.max))
        {
            error = "Giá trị phải từ " + range.min.ToString("R", Invariant) + " đến " + range.max.ToString("R", Invariant) + ".";
            return false;
        }
        switch (kind)
        {
            case SerializedPropertyNumericType.Int32: prop.intValue = (int)integer; break;
            case SerializedPropertyNumericType.Int64: prop.longValue = integer; break;
            case SerializedPropertyNumericType.Float: prop.floatValue = (float)value; break;
            case SerializedPropertyNumericType.Double: prop.doubleValue = value; break;
        }
        error = null;
        return true;
    }
}

using System.Globalization;
using System.Text;
using Ewan.API.Compat.Input;

namespace Ewan.API.Compat.Output;

/// <summary>
/// <c>json_encode($value)</c> as Laravel's <c>response()-&gt;json()</c> sends it (flags 0, PHP 8 serialize_precision
/// -1): <c>/</c> escaped, non-ASCII as lowercase <c>\uXXXX</c>, whole floats without <c>.0</c>, PHP's exponent form,
/// a <see cref="PhpMap"/> is a list only when its keys are exactly 0..n-1 in order (else an object; empty = <c>[]</c>).
/// Verified byte-for-byte against Laravel (tools/compat/response-parity-probe.php).
/// </summary>
public static class PhpJson
{
    public static string Serialize(object? value)
    {
        var builder = new StringBuilder();
        Write(builder, value);
        return builder.ToString();
    }

    private static void Write(StringBuilder b, object? value)
    {
        switch (value)
        {
            case null:
                b.Append("null");
                break;
            case bool flag:
                b.Append(flag ? "true" : "false");
                break;
            case string text:
                WriteString(b, text);
                break;
            case int or long or short or sbyte or byte or ushort or uint:
                b.Append(Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
                break;
            case ulong unsigned:
                b.Append(unsigned.ToString(CultureInfo.InvariantCulture));
                break;
            case double real:
                b.Append(FormatFloat(real));
                break;
            case float single:
                b.Append(FormatFloat(single));
                break;
            case decimal money:
                b.Append(FormatFloat((double)money));
                break;
            case PhpMap map:
                WriteMap(b, map);
                break;
            case System.Collections.IEnumerable sequence:
                b.Append('[');
                var first = true;
                foreach (var item in sequence)
                {
                    b.Append(first ? "" : ",");
                    Write(b, item);
                    first = false;
                }

                b.Append(']');
                break;
            default:
                throw new NotSupportedException($"PhpJson cannot encode {value.GetType().Name}; build responses from PhpMap and scalars.");
        }
    }

    private static void WriteMap(StringBuilder b, PhpMap map)
    {
        var isList = true;
        for (var i = 0; i < map.Count && isList; i++)
        {
            isList = map.Entries[i].Key is long key && key == i;
        }

        b.Append(isList ? '[' : '{');
        for (var i = 0; i < map.Count; i++)
        {
            if (i > 0)
            {
                b.Append(',');
            }

            if (!isList)
            {
                WriteString(b, Convert.ToString(map.Entries[i].Key, CultureInfo.InvariantCulture)!);
                b.Append(':');
            }

            Write(b, map.Entries[i].Value);
        }

        b.Append(isList ? ']' : '}');
    }

    private static void WriteString(StringBuilder b, string text)
    {
        b.Append('"');
        foreach (var c in text)
        {
            switch (c)
            {
                case '"': b.Append(@"\"""); break;
                case '\\': b.Append(@"\\"); break;
                case '/': b.Append(@"\/"); break;
                case '\b': b.Append(@"\b"); break;
                case '\f': b.Append(@"\f"); break;
                case '\n': b.Append(@"\n"); break;
                case '\r': b.Append(@"\r"); break;
                case '\t': b.Append(@"\t"); break;
                default:
                    if (c < 0x20 || c > 0x7E)
                    {
                        b.Append(@"\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        b.Append(c);
                    }

                    break;
            }
        }

        b.Append('"');
    }

    /// <summary>PHP <c>smart_str_append_double(precision 17, zero_frac false)</c> with shortest round-trip digits.</summary>
    internal static string FormatFloat(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new NotSupportedException("json_encode fails on INF/NAN");
        }

        if (value == 0)
        {
            return double.IsNegative(value) ? "-0" : "0";
        }

        var (negative, digits, decimalPoint) = Decompose(value);
        var sign = negative ? "-" : "";
        if (decimalPoint > 17 || decimalPoint < -3)
        {
            var mantissa = digits.Length == 1 ? digits + ".0" : digits[0] + "." + digits[1..];
            var exponent = decimalPoint - 1;
            return sign + mantissa + "e" + (exponent < 0 ? "-" : "+") + Math.Abs(exponent).ToString(CultureInfo.InvariantCulture);
        }

        if (decimalPoint <= 0)
        {
            return sign + "0." + new string('0', -decimalPoint) + digits;
        }

        return decimalPoint >= digits.Length
            ? sign + digits + new string('0', decimalPoint - digits.Length)
            : sign + digits[..decimalPoint] + "." + digits[decimalPoint..];
    }

    /// <summary>Shortest round-trip significant digits and the position of the decimal point (value = 0.DIGITS × 10^point).</summary>
    private static (bool Negative, string Digits, int DecimalPoint) Decompose(double value)
    {
        var shortest = Math.Abs(value).ToString("R", CultureInfo.InvariantCulture);
        var exponentIndex = shortest.IndexOfAny(['E', 'e']);
        var mantissa = exponentIndex >= 0 ? shortest[..exponentIndex] : shortest;
        var exponent = exponentIndex >= 0 ? int.Parse(shortest[(exponentIndex + 1)..], CultureInfo.InvariantCulture) : 0;
        var dot = mantissa.IndexOf('.', StringComparison.Ordinal);
        var integerPart = dot >= 0 ? mantissa[..dot] : mantissa;
        var fraction = dot >= 0 ? mantissa[(dot + 1)..] : "";
        var allDigits = (integerPart + fraction).TrimStart('0');
        var leadingZeros = (integerPart + fraction).Length - allDigits.Length;
        var point = integerPart.Length + exponent - leadingZeros;
        return (value < 0, allDigits.TrimEnd('0'), point);
    }
}

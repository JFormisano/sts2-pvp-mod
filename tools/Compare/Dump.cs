using System.Collections;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace Sts2Pvp.Compare;

/// <summary>Writes any result as text with every public property, so a change anywhere in it shows.</summary>
internal static class Dump
{
    public static string Of(object? value)
    {
        var sb = new StringBuilder();
        Write(sb, value);
        return sb.ToString();
    }

    public static string Digest(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)), 0, 8).ToLowerInvariant();

    private static void Write(StringBuilder sb, object? value)
    {
        switch (value)
        {
            case null: sb.Append('-'); break;
            case string s: sb.Append('"').Append(s).Append('"'); break;
            case IFormattable f: sb.Append(f.ToString(null, System.Globalization.CultureInfo.InvariantCulture)); break;
            case bool b: sb.Append(b ? '1' : '0'); break;
            case IDictionary d:
                sb.Append('{');
                foreach (var key in d.Keys.Cast<object>().OrderBy(k => k.ToString(), StringComparer.Ordinal)) { Write(sb, key); sb.Append(':'); Write(sb, d[key]); sb.Append(','); }
                sb.Append('}');
                break;
            case IEnumerable list:
                sb.Append('[');
                foreach (var item in list) { Write(sb, item); sb.Append(','); }
                sb.Append(']');
                break;
            default:
                var type = value.GetType();
                sb.Append(type.Name).Append('(');
                foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.GetIndexParameters().Length == 0).OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    sb.Append(p.Name).Append('=');
                    Write(sb, p.GetValue(value));
                    sb.Append(' ');
                }
                sb.Append(')');
                break;
        }
    }
}

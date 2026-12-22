using System.Globalization;

namespace WiringSim.Core.Services;

/// <summary>
/// Helper parse số liệu đầu vào UI độc lập CurrentCulture (FEAT-005 I2b, BH-11):
/// - TryParseDouble: chấp nhận cả dấu '.' và dấu ',' đơn lẻ làm dấu thập phân; từ chối chuỗi trộn '.' và ','.
/// - TryParseInt: parse số nguyên theo CultureInfo.InvariantCulture.
/// </summary>
public static class NumericParse
{
    public static bool TryParseDouble(string? s, out double v)
    {
        v = 0;
        if (string.IsNullOrWhiteSpace(s))
            return false;

        string trimmed = s.Trim();
        bool hasDot = trimmed.Contains('.');
        bool hasComma = trimmed.Contains(',');

        // Từ chối chuỗi trộn cả '.' và ',' (vd. "12.5,6") hoặc nhiều dấu ',' (vd. "1,2,3")
        if (hasDot && hasComma)
            return false;

        if (hasComma)
        {
            if (trimmed.IndexOf(',') != trimmed.LastIndexOf(','))
                return false;

            trimmed = trimmed.Replace(',', '.');
        }

        if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) ||
            double.IsNaN(parsed) ||
            double.IsInfinity(parsed))
        {
            return false;
        }

        v = parsed;
        return true;
    }

    public static bool TryParseInt(string? s, out int v)
    {
        v = 0;
        if (string.IsNullOrWhiteSpace(s))
            return false;

        return int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v);
    }
}

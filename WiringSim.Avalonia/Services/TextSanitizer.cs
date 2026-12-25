using System;
using System.Text;

namespace WiringSim.Avalonia.Services;

/// <summary>
/// Loại bỏ các ký tự Emoji / Dingbat không tồn tại trong bộ font nhúng Inter &amp; JetBrains Mono
/// khi hiển thị chuỗi động từ WiringSim.Core (cảnh báo ngắn mạch, hướng dẫn mạch mẫu, netlist...),
/// đảm bảo không bao giờ xuất hiện ô vuông lỗi (tofu) trên Android trong khi giữ nguyên bản WPF.
/// </summary>
public static class TextSanitizer
{
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        // Fast-path: hầu hết chuỗi đều là Latin/Tiếng Việt chuẩn (<= 0x22FF và không có surrogate)
        bool needsClean = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsSurrogate(c) || IsUnsupportedSymbol(c))
            {
                needsClean = true;
                break;
            }
        }
        if (!needsClean) return text;

        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c))
            {
                // Bỏ qua cặp surrogate Emoji (U+10000..U+10FFFF)
                if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    i++;
                continue;
            }
            if (char.IsLowSurrogate(c) || c == '\uFE0F' || c == '\uFE0E' || c == '\u200D')
                continue;

            switch (c)
            {
                case '\u2713': // check mark
                case '\u2714':
                    sb.Append("[OK]");
                    continue;
                case '\u2715': // cross mark
                case '\u2716':
                case '\u274C':
                    sb.Append('X');
                    continue;
                case '\u26A0': // warning sign
                    sb.Append("[!]");
                    continue;
                case '\u2393': // direct current symbol
                    sb.Append("DC");
                    continue;
                case '\u21BB': // clockwise arrow
                    sb.Append("CW");
                    continue;
                case '\u21BA': // counterclockwise arrow
                    sb.Append("CCW");
                    continue;
                case '\u25CF': // black circle
                case '\u25B6': // play triangle
                case '\u25BE': // small down triangle
                case '\u25B2': // up triangle
                case '\u25BC': // down triangle
                case '\u2605': // star
                case '\u26A1': // high voltage
                case '\u23F1': // stopwatch
                case '\u23F3': // hourglass
                case '\u23F9': // stop
                case '\u2699': // gear
                case '\u2328': // keyboard
                case '\u270F': // pencil
                case '\u2795': // heavy plus
                case '\u2796': // heavy minus
                case '\u2B91': // return arrow
                    continue;
            }

            if (IsUnsupportedSymbol(c))
                continue;

            sb.Append(c);
        }

        // Thu gọn khoảng trắng thừa sau khi bỏ biểu tượng đầu/giữa chuỗi
        string result = sb.ToString();
        while (result.Contains("  ", StringComparison.Ordinal))
            result = result.Replace("  ", " ", StringComparison.Ordinal);

        result = result.Replace("[ ", "[", StringComparison.Ordinal)
                       .Replace(" ]", "]", StringComparison.Ordinal);

        return result.Trim();
    }

    /// <summary>
    /// Sanitizes UI display labels (property sheets, menus, toolbars): calls <see cref="Clean"/>,
    /// maps Unicode arrows (U+2190..U+21FF) to crisp ASCII where needed, strips unsupported
    /// Miscellaneous Mathematical Symbols-B (U+2980..U+29FF), collapses repeated whitespace, and
    /// deduplicates leading "CW "/"CCW " prefixes when already present in the label.
    /// Preserves U+00BB (») verbatim and returns the original string with zero allocation on the fast-path.
    /// </summary>
    public static string CleanDisplayLabel(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        // Zero-allocation ASCII fast-path
        bool needsClean = char.IsWhiteSpace(text[0])
            || char.IsWhiteSpace(text[^1])
            || text.StartsWith("CW ", StringComparison.Ordinal)
            || text.StartsWith("CCW ", StringComparison.Ordinal);

        if (!needsClean)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsSurrogate(c)
                    || IsUnsupportedSymbol(c)
                    || IsArrowOrUnsupportedMathSymbol(c)
                    || (c == ' ' && i + 1 < text.Length && text[i + 1] == ' '))
                {
                    needsClean = true;
                    break;
                }
            }
        }
        if (!needsClean)
            return text;

        string cleaned = Clean(text);
        var sb = new StringBuilder(cleaned.Length);
        for (int i = 0; i < cleaned.Length; i++)
        {
            char c = cleaned[i];
            if (c == '\u2192')
            {
                sb.Append("->");
                continue;
            }
            if (c == '\u2190')
            {
                sb.Append("<-");
                continue;
            }
            if (c == '\u2194')
            {
                sb.Append("<->");
                continue;
            }
            if (IsArrowOrUnsupportedMathSymbol(c))
                continue;

            sb.Append(c);
        }

        string s = sb.ToString();
        while (s.Contains("  ", StringComparison.Ordinal))
            s = s.Replace("  ", " ", StringComparison.Ordinal);
        s = s.Trim();

        if (s.StartsWith("CW ", StringComparison.Ordinal))
        {
            string rest = s.Substring(3).TrimStart();
            if (rest.Contains("CW", StringComparison.OrdinalIgnoreCase))
                s = rest;
        }
        else if (s.StartsWith("CCW ", StringComparison.Ordinal))
        {
            string rest = s.Substring(4).TrimStart();
            if (rest.Contains("CCW", StringComparison.OrdinalIgnoreCase))
                s = rest;
        }

        return s;
    }

    private static bool IsArrowOrUnsupportedMathSymbol(char c) =>
        (c >= '\u2190' && c <= '\u21FF')
        || (c >= '\u2980' && c <= '\u29FF');

    private static bool IsUnsupportedSymbol(char c) =>
        c == '\uFE0F'
        || c == '\uFE0E'
        || c == '\u200D'
        || (c >= '\u2300' && c <= '\u27BF')
        || (c >= '\u2B00' && c <= '\u2BFF')
        || c == '\u21BA'
        || c == '\u21BB'
        || c == '\u21C4'
        || c == '\u21C5'
        || c == '\u29C9';
}

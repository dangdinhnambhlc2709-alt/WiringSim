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

    private static bool IsUnsupportedSymbol(char c) =>
        c == '\uFE0F'
        || c == '\uFE0E'
        || c == '\u200D'
        || (c >= '\u2300' && c <= '\u27BF')
        || (c >= '\u2B00' && c <= '\u2BFF')
        || c == '\u21BA'
        || c == '\u21BB';
}

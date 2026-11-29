using System.Text;
using System.Xml;

namespace InboxHero.AnalyticsService.Infrastructure.Exports;

public static class ExcelXmlSanitizer
{
    public const int MaxCellTextLength = 32_767;

    public static string Sanitize(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(Math.Min(value.Length, MaxCellTextLength));
        var index = 0;
        while (index < value.Length && builder.Length < MaxCellTextLength)
        {
            var current = value[index];
            if (char.IsHighSurrogate(current))
            {
                if (index + 1 < value.Length &&
                    char.IsLowSurrogate(value[index + 1]) &&
                    XmlConvert.IsXmlSurrogatePair(value[index + 1], current) &&
                    builder.Length + 2 <= MaxCellTextLength)
                {
                    builder.Append(current);
                    builder.Append(value[index + 1]);
                    index += 2;
                    continue;
                }

                index++;
                continue;
            }

            if (!char.IsLowSurrogate(current) && XmlConvert.IsXmlChar(current))
            {
                builder.Append(current);
            }

            index++;
        }

        return builder.ToString();
    }
}

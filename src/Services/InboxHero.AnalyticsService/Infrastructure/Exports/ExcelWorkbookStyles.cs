using System.Globalization;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Spreadsheet;

namespace InboxHero.AnalyticsService.Infrastructure.Exports;

internal static class ExcelWorkbookStyles
{
    public const uint DefaultStyleIndex = 0u;
    public const uint HeaderStyleIndex = 1u;
    public const uint SectionStyleIndex = 2u;

    public static Stylesheet CreateStylesheet()
    {
        var fonts = new Fonts(
            new Font(new FontSize { Val = 11 }, new FontName { Val = "Calibri" }),
            new Font(new Bold(), new FontSize { Val = 11 }, new FontName { Val = "Calibri" }),
            new Font(new Bold(), new FontSize { Val = 12 }, new FontName { Val = "Calibri" }));

        var fills = new Fills(
            new Fill { PatternFill = new PatternFill { PatternType = PatternValues.None } },
            new Fill { PatternFill = new PatternFill { PatternType = PatternValues.Gray125 } },
            new Fill
            {
                PatternFill = new PatternFill
                {
                    PatternType = PatternValues.Solid,
                    ForegroundColor = new ForegroundColor { Rgb = new HexBinaryValue("FFE8EEF5") }
                }
            });

        var borders = new Borders();
        borders.AppendChild(new Border());

        var cellFormats = new CellFormats(
            new CellFormat { FontId = 0, FillId = 0, BorderId = 0 },
            new CellFormat { FontId = 1, FillId = 2, BorderId = 0, ApplyFont = true, ApplyFill = true },
            new CellFormat { FontId = 2, FillId = 0, BorderId = 0, ApplyFont = true });

        return new Stylesheet(fonts, fills, borders, cellFormats);
    }

    public static void WriteHeaderRow(OpenXmlWriter writer, params ReadOnlySpan<string> headers)
    {
        writer.WriteStartElement(new Row());
        foreach (var header in headers)
        {
            WriteInlineStringCell(writer, header, HeaderStyleIndex);
        }

        writer.WriteEndElement();
    }

    public static void WriteSectionRow(OpenXmlWriter writer, string title)
    {
        writer.WriteStartElement(new Row());
        WriteInlineStringCell(writer, title, SectionStyleIndex);
        writer.WriteEndElement();
    }

    public static void WriteKeyValueRow(OpenXmlWriter writer, string key, string? value)
    {
        writer.WriteStartElement(new Row());
        WriteInlineStringCell(writer, key);
        WriteInlineStringCell(writer, value);
        writer.WriteEndElement();
    }

    public static void WriteKeyValueNumberRow(OpenXmlWriter writer, string key, long value)
    {
        writer.WriteStartElement(new Row());
        WriteInlineStringCell(writer, key);
        WriteNumberCell(writer, value);
        writer.WriteEndElement();
    }

    public static void WriteKeyValueNumberRow(OpenXmlWriter writer, string key, double value)
    {
        writer.WriteStartElement(new Row());
        WriteInlineStringCell(writer, key);
        WriteNumberCell(writer, value);
        writer.WriteEndElement();
    }

    public static void WriteInlineStringCell(OpenXmlWriter writer, string? value, uint styleIndex = DefaultStyleIndex)
    {
        var cell = styleIndex == DefaultStyleIndex
            ? new Cell { DataType = CellValues.InlineString }
            : new Cell { DataType = CellValues.InlineString, StyleIndex = styleIndex };

        writer.WriteStartElement(cell);
        writer.WriteStartElement(new InlineString());
        writer.WriteElement(new Text(ExcelXmlSanitizer.Sanitize(value)));
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    public static void WriteNumberCell(OpenXmlWriter writer, long value, uint styleIndex = DefaultStyleIndex)
    {
        WriteFormattedNumberCell(writer, value.ToString(CultureInfo.InvariantCulture), styleIndex);
    }

    public static void WriteNumberCell(OpenXmlWriter writer, double value, uint styleIndex = DefaultStyleIndex)
    {
        WriteFormattedNumberCell(writer, value.ToString("0.##", CultureInfo.InvariantCulture), styleIndex);
    }

    private static void WriteFormattedNumberCell(OpenXmlWriter writer, string formattedValue, uint styleIndex)
    {
        var cell = styleIndex == DefaultStyleIndex
            ? new Cell { DataType = CellValues.Number }
            : new Cell { DataType = CellValues.Number, StyleIndex = styleIndex };

        writer.WriteStartElement(cell);
        writer.WriteElement(new CellValue(formattedValue));
        writer.WriteEndElement();
    }
}

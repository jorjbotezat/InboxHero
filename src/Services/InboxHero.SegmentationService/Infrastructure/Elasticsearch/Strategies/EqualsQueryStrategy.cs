using System.Globalization;

namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

public sealed class EqualsQueryStrategy : ICriteriaQueryStrategy
{
    public CriteriaOperation Operation => CriteriaOperation.Equals;

    public Query BuildQuery(string field, string value) => BuildTermQuery(field, value);

    internal static TermQuery BuildTermQuery(string field, string value)
    {
        if (!ContactFieldPathResolver.TryResolveFieldType(field, out var fieldType))
        {
            fieldType = ContactFieldType.String;
        }

        return fieldType switch
        {
            ContactFieldType.Number => new TermQuery
            {
                Field = field,
                Value = FieldValue.FromValue(double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture))
            },
            ContactFieldType.Boolean => new TermQuery
            {
                Field = field,
                Value = FieldValue.FromValue(bool.Parse(value))
            },
            ContactFieldType.Date => new TermQuery
            {
                Field = field,
                Value = FieldValue.FromValue(
                    DateTimeOffset.Parse(
                        value,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal)
                    .ToString("O", CultureInfo.InvariantCulture))
            },
            _ => new TermQuery
            {
                Field = field + ".keyword",
                Value = FieldValue.FromValue(value)
            }
        };
    }
}

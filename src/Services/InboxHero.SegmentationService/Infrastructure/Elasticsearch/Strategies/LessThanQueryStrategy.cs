using System.Globalization;

namespace InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;

public sealed class LessThanQueryStrategy : ICriteriaQueryStrategy
{
    public CriteriaOperation Operation => CriteriaOperation.LessThan;

    public Query BuildQuery(string field, string value)
    {
        if (ContactFieldPathResolver.TryResolveFieldType(field, out var fieldType) &&
            fieldType == ContactFieldType.Date)
        {
            var dt = DateTimeOffset.Parse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal).UtcDateTime;

            return new DateRangeQuery
            {
                Field = new Field(field),
                Lt = DateMath.Anchored(dt)
            };
        }

        return new NumberRangeQuery
        {
            Field = new Field(field),
            Lt = double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture)
        };
    }
}

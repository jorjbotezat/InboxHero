namespace InboxHero.ContactManagementApi.Infrastructure.Elasticsearch;

public sealed class ContactEventIndex : IEventIndexTemplate
{
    public const string TemplateNameConst = ResourceNames.ElasticsearchIndex.ContactsTemplateName;
    public const string IndexPatternConst = ResourceNames.ElasticsearchIndex.ContactsIndexPattern;

    public string TemplateName => TemplateNameConst;

    public Action<PutIndexTemplateRequestDescriptor> Selector =>
        t => t
            .IndexPatterns(IndexPatternConst)
            .Template(new IndexTemplateMapping
            {
                Settings = new IndexSettings
                {
                    NumberOfShards = 1,
                    NumberOfReplicas = 0
                },
                Mappings = BuildTypeMapping()
            });

    public static TypeMapping BuildTypeMapping() =>
        new()
        {
            Properties = BuildProperties(),
            DynamicTemplates = BuildDynamicTemplates()
        };

    private static Properties BuildProperties() =>
        new()
        {
            { "tenantId", new KeywordProperty() },
            { "id", new KeywordProperty() },
            { "email", CreateKeywordTextProperty() },
            { "firstName", CreateKeywordTextProperty() },
            { "lastName", CreateKeywordTextProperty() },
            { "phoneNumber", CreateKeywordTextProperty() },
            { "company", CreateKeywordTextProperty() },
            { "jobTitle", CreateKeywordTextProperty() },
            { "createdAt", new DateProperty() },
            { "lastModifiedAt", new DateProperty() }
        };

    private static Dictionary<string, DynamicTemplate> BuildDynamicTemplates() =>
        new()
        {
            ["custom_strings"] = new DynamicTemplate
            {
                PathMatch = ["customFields.string.*"],
                Mapping = CreateKeywordTextProperty()
            },
            ["custom_numbers"] = new DynamicTemplate
            {
                PathMatch = ["customFields.number.*"],
                Mapping = new DoubleNumberProperty()
            },
            ["custom_dates"] = new DynamicTemplate
            {
                PathMatch = ["customFields.date.*"],
                Mapping = new DateProperty()
            },
            ["custom_booleans"] = new DynamicTemplate
            {
                PathMatch = ["customFields.boolean.*"],
                Mapping = new BooleanProperty()
            }
        };

    private static TextProperty CreateKeywordTextProperty() =>
        new()
        {
            Fields = new Properties
            {
                { "keyword", new KeywordProperty() }
            }
        };
}

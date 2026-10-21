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

    public static TypeMapping BuildTypeMapping()
    {
        var properties = new Properties
        {
            {
                "tenantId", new KeywordProperty()
            },
            {
                "id", new KeywordProperty()
            },
            {
                "email", new TextProperty
                {
                    Fields = new Properties
                    {
                        { "keyword", new KeywordProperty() }
                    }
                }
            },
            {
                "firstName", new TextProperty
                {
                    Fields = new Properties
                    {
                        { "keyword", new KeywordProperty() }
                    }
                }
            },
            {
                "lastName", new TextProperty
                {
                    Fields = new Properties
                    {
                        { "keyword", new KeywordProperty() }
                    }
                }
            },
            {
                "phoneNumber", new TextProperty
                {
                    Fields = new Properties
                    {
                        { "keyword", new KeywordProperty() }
                    }
                }
            },
            {
                "company", new TextProperty
                {
                    Fields = new Properties
                    {
                        { "keyword", new KeywordProperty() }
                    }
                }
            },
            {
                "jobTitle", new TextProperty
                {
                    Fields = new Properties
                    {
                        { "keyword", new KeywordProperty() }
                    }
                }
            },
            {
                "createdAt", new DateProperty()
            },
            {
                "lastModifiedAt", new DateProperty()
            }
        };

        return new TypeMapping
        {
            Properties = properties,
            DynamicTemplates = new Dictionary<string, DynamicTemplate>
            {
                ["custom_strings"] = new DynamicTemplate
                {
                    PathMatch = ["customFields.string.*"],
                    Mapping = new TextProperty
                    {
                        Fields = new Properties
                        {
                            { "keyword", new KeywordProperty() }
                        }
                    }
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
            }
        };
    }
}

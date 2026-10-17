using System.Text.Json.Serialization;

namespace InboxHero.Shared.Contracts.Contacts;

[JsonConverter(typeof(JsonStringEnumConverter<ContactFieldType>))]
public enum ContactFieldType
{
    String,
    Number,
    Date,
    Boolean
}

namespace InboxHero.Shared.Contracts.Contacts;

public static class ContactCustomFieldsExtensions
{
    extension(ContactCustomFieldsDocument doc)
    {
        public string? this[string fieldName]
        {
            get => doc.Strings.TryGetValue(fieldName, out var value) ? value : null;
            set
            {
                if (value is not null)
                {
                    doc.Strings[fieldName] = value;
                }
                else
                {
                    doc.Strings.Remove(fieldName);
                }
            }
        }
    }
}

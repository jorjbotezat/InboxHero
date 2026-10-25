using System.Globalization;
using Bogus;
using InboxHero.ContactManagementApi.Grpc;

namespace InboxHero.AppHost.Services;

public static class SeedDataGenerator
{
    public const int DefaultSeedContactCount = 300;

    public static List<SeedContactItem> GenerateFakeContacts(int count)
    {
        var faker = new Faker("en");
        var countries = new[] { "Germany", "France", "United Kingdom", "Spain", "Italy", "United States", "Canada" };
        var tiers = new[] { "Free", "Starter", "Pro", "Enterprise" };

        var items = new List<SeedContactItem>(count);
        var seenEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < count; i++)
        {
            var firstName = faker.Name.FirstName();
            var lastName = faker.Name.LastName();
            var email = faker.Internet.ExampleEmail(firstName, lastName);

            // Ensure unique email addresses across the seeded dataset (RFC 2606 reserved domains)
            if (!seenEmails.Add(email))
            {
                email = faker.Internet.ExampleEmail(firstName, $"{lastName}{i}");
                seenEmails.Add(email);
            }

            var phone = faker.Phone.PhoneNumber("+1##########");
            var company = faker.Company.CompanyName();
            var jobTitle = faker.Name.JobTitle();

            var tier = faker.PickRandom(tiers);
            var country = faker.PickRandom(countries);
            var ltv = Math.Round(faker.Random.Double(20, 4500), 2).ToString(CultureInfo.InvariantCulture);
            var isVip = (tier == "Enterprise" && faker.Random.Bool(0.6f))
                ? "true"
                : (faker.Random.Bool(0.1f) ? "true" : "false");
            var signupDate = faker.Date.Past(2).ToString("O");

            var item = new SeedContactItem
            {
                Email = email,
                FirstName = firstName,
                LastName = lastName,
                PhoneNumber = phone,
                Company = company,
                JobTitle = jobTitle
            };

            item.CustomFields["subscription_tier"] = tier;
            item.CustomFields["country"] = country;
            item.CustomFields["lifetime_value"] = ltv;
            item.CustomFields["is_vip"] = isVip;
            item.CustomFields["signup_date"] = signupDate;

            items.Add(item);
        }

        return items;
    }
}

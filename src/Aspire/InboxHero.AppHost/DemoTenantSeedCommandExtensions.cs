using System.Globalization;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Bogus;
using Grpc.Net.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using InboxHero.ContactManagementApi.Grpc;
using InboxHero.SegmentationService.Grpc;
using InboxHero.TenantManagementService.Grpc;

namespace InboxHero.AppHost;

public static class DemoTenantSeedCommandExtensions
{
    public static IResourceBuilder<ProjectResource> AddDemoTenantSeedCommands(
        this IResourceBuilder<ProjectResource> tenantResource,
        IResourceBuilder<ProjectResource> contactResource,
        IResourceBuilder<ProjectResource> segmentResource)
    {
        // 1. Full Multi-step Wizard on TenantManagementService
        tenantResource.WithCommand(
            name: "seed-demo-tenant-flow",
            displayName: "Seed Demo Tenant (Interactive)",
            executeCommand: async context =>
            {
                var logger = context.Services.GetRequiredService<ILoggerFactory>()
                    .CreateLogger("DemoTenantSeeder");
                var interactionService = context.Services.GetService<IInteractionService>();

                try
                {
                    logger.LogInformation("Starting Multi-Step Demo Tenant Seed Flow...");

                    var tenantUrl = GetEndpointUrl(tenantResource);
                    var contactUrl = GetEndpointUrl(contactResource);
                    var segmentUrl = GetEndpointUrl(segmentResource);

                    using var tenantChannel = GrpcChannel.ForAddress(tenantUrl);
                    var tenantClient = new TenantSeedGrpc.TenantSeedGrpcClient(tenantChannel);

                    // Step 1: Prompt user for Tenant Name if interaction service is available
                    var tenantName = $"Demo Tenant ({DateTime.UtcNow:yyyy-MM-dd HH:mm})";
                    if (interactionService is not null && interactionService.IsAvailable)
                    {
                        var nameInput = new InteractionInput
                        {
                            Name = "tenantName",
                            Label = "Tenant Name",
                            Description = "Enter a name for the new demo tenant organization:",
                            InputType = InputType.Text,
                            Required = true,
                            Value = $"Demo Tenant {DateTime.Now:MMM dd}"
                        };

                        var namePrompt = await interactionService.PromptInputAsync(
                            title: "Seed Demo Tenant - Organization Name",
                            message: "Enter the name for the new tenant to create in Keycloak and SQL Server:",
                            input: nameInput,
                            cancellationToken: context.CancellationToken);

                        if (namePrompt.Canceled)
                        {
                            logger.LogInformation("Seed flow was canceled by user during tenant name entry.");
                            return CommandResults.Success();
                        }

                        if (!string.IsNullOrWhiteSpace(namePrompt.Data?.Value))
                        {
                            tenantName = namePrompt.Data.Value.Trim();
                        }
                    }

                    // Step 2: Create the demo tenant via gRPC in TenantManagementService
                    logger.LogInformation("Creating Demo Tenant '{TenantName}' in Keycloak and SQL Server via gRPC...", tenantName);
                    var createTenantResponse = await tenantClient.CreateDemoTenantAsync(
                        new CreateDemoTenantRequest
                        {
                            TenantName = tenantName,
                            OwnerEmail = "owner@inboxhero.local"
                        },
                        cancellationToken: context.CancellationToken);

                    if (!createTenantResponse.Success)
                    {
                        var errMsg = $"Failed to create demo tenant: {createTenantResponse.Message}";
                        logger.LogError(errMsg);
                        return CommandResults.Failure(errMsg);
                    }

                    var selectedTenantId = createTenantResponse.TenantId;
                    logger.LogInformation("Demo Tenant created with TenantId: {TenantId} and Name: '{TenantName}'", selectedTenantId, tenantName);

                    // Step 3: Fetch available tenants and prompt user with interactive dropdown (pre-selecting the new tenant)
                    var getTenantsResponse = await tenantClient.GetTenantsAsync(
                        new GetTenantsRequest(),
                        cancellationToken: context.CancellationToken);

                    if (interactionService is not null && interactionService.IsAvailable)
                    {
                        var tenantChoices = getTenantsResponse.Tenants
                            .Select(t => new KeyValuePair<string, string>(t.TenantId, $"{t.Name} ({t.TenantId})"))
                            .ToList();

                        if (tenantChoices.Count == 0)
                        {
                            tenantChoices.Add(new KeyValuePair<string, string>(selectedTenantId, $"New Demo Tenant ({selectedTenantId})"));
                        }

                        var tenantInput = new InteractionInput
                        {
                            Name = "tenantId",
                            Label = "Target Tenant",
                            Description = "Select which tenant should be populated with custom fields, 300 contacts, and segments.",
                            InputType = InputType.Choice,
                            Required = true,
                            Options = tenantChoices,
                            Value = selectedTenantId
                        };

                        var promptResponse = await interactionService.PromptInputAsync(
                            title: "Seed Demo Tenant Contacts & Segments",
                            message: "Select the tenant workspace to populate with demo data:",
                            input: tenantInput,
                            cancellationToken: context.CancellationToken);

                        if (promptResponse.Canceled)
                        {
                            logger.LogInformation("Seed flow was canceled by the user during tenant selection.");
                            return CommandResults.Success();
                        }

                        if (!string.IsNullOrWhiteSpace(promptResponse.Data?.Value))
                        {
                            selectedTenantId = promptResponse.Data.Value;
                        }
                    }

                    logger.LogInformation("Seeding demo data into TenantId: {TenantId}", selectedTenantId);

                    // Step 3: Seed Custom Fields in ContactManagementApi
                    logger.LogInformation("Step 3: Seeding Custom Fields in ContactManagementApi via gRPC...");
                    using var contactChannel = GrpcChannel.ForAddress(contactUrl);
                    var contactClient = new ContactSeedGrpc.ContactSeedGrpcClient(contactChannel);

                    var fieldsResponse = await contactClient.SeedCustomFieldsAsync(
                        new SeedCustomFieldsRequest { TenantId = selectedTenantId },
                        cancellationToken: context.CancellationToken);

                    if (!fieldsResponse.Success)
                    {
                        var errMsg = $"Failed to seed custom fields: {fieldsResponse.Message}";
                        logger.LogError(errMsg);
                        return CommandResults.Failure(errMsg);
                    }

                    // Step 4: Generate 300 realistic contacts using Bogus and seed them
                    logger.LogInformation("Step 4: Generating 300 realistic contacts with Bogus...");
                    var fakeContacts = GenerateFakeContacts(300);

                    var seedContactsRequest = new SeedContactsRequest
                    {
                        TenantId = selectedTenantId
                    };
                    seedContactsRequest.Contacts.AddRange(fakeContacts);

                    logger.LogInformation("Sending 300 contacts to ContactManagementApi via gRPC...");
                    var contactsResponse = await contactClient.SeedContactsAsync(
                        seedContactsRequest,
                        cancellationToken: context.CancellationToken);

                    if (!contactsResponse.Success)
                    {
                        var errMsg = $"Failed to seed contacts: {contactsResponse.Message}";
                        logger.LogError(errMsg);
                        return CommandResults.Failure(errMsg);
                    }

                    // Step 5: Seed Segments in SegmentationService
                    logger.LogInformation("Step 5: Seeding Segments in SegmentationService via gRPC...");
                    using var segmentChannel = GrpcChannel.ForAddress(segmentUrl);
                    var segmentClient = new SegmentSeedGrpc.SegmentSeedGrpcClient(segmentChannel);

                    var segmentsResponse = await segmentClient.SeedSegmentsAsync(
                        new SeedSegmentsRequest { TenantId = selectedTenantId },
                        cancellationToken: context.CancellationToken);

                    if (!segmentsResponse.Success)
                    {
                        var errMsg = $"Failed to seed segments: {segmentsResponse.Message}";
                        logger.LogError(errMsg);
                        return CommandResults.Failure(errMsg);
                    }

                    var summaryMessage = $"Successfully seeded tenant {selectedTenantId} with {fieldsResponse.FieldsCreated} custom fields, {contactsResponse.ContactsCreated} contacts, and {segmentsResponse.SegmentsCreated} segments!";
                    logger.LogInformation(summaryMessage);

                    if (interactionService is not null && interactionService.IsAvailable)
                    {
                        await interactionService.PromptNotificationAsync(
                            title: "Demo Tenant Seeding Complete",
                            message: summaryMessage,
                            cancellationToken: context.CancellationToken);
                    }

                    return CommandResults.Success();
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Unexpected error during demo tenant seeding flow.");
                    return CommandResults.Failure($"Unexpected error: {ex.Message}");
                }
            },
            commandOptions: new CommandOptions
            {
                IconName = "DatabaseArrowUp",
                IconVariant = IconVariant.Filled,
                Description = "Interactively creates a new demo tenant (or selects an existing tenant) and seeds 5 custom fields, 300 contacts, and 3 segments via gRPC."
            });

        // 2. Individual Seed Contacts command on ContactManagementApi
        contactResource.WithCommand(
            name: "seed-tenant-contacts",
            displayName: "Seed Contacts (300 with Bogus)",
            executeCommand: async context =>
            {
                var logger = context.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ContactSeeder");
                var interactionService = context.Services.GetService<IInteractionService>();

                try
                {
                    var tenantUrl = GetEndpointUrl(tenantResource);
                    var contactUrl = GetEndpointUrl(contactResource);

                    using var tenantChannel = GrpcChannel.ForAddress(tenantUrl);
                    var tenantClient = new TenantSeedGrpc.TenantSeedGrpcClient(tenantChannel);

                    var getTenantsResponse = await tenantClient.GetTenantsAsync(
                        new GetTenantsRequest(),
                        cancellationToken: context.CancellationToken);

                    var tenantChoices = getTenantsResponse.Tenants
                        .Select(t => new KeyValuePair<string, string>(t.TenantId, $"{t.Name} ({t.TenantId})"))
                        .ToList();

                    if (tenantChoices.Count == 0)
                    {
                        return CommandResults.Failure("No tenants found. Run 'Seed Demo Tenant' on TenantManagementService first.");
                    }

                    var selectedTenantId = tenantChoices[0].Key;

                    if (interactionService is not null && interactionService.IsAvailable)
                    {
                        var promptResponse = await interactionService.PromptInputAsync(
                            title: "Seed Contacts",
                            message: "Select tenant to seed 300 contacts into:",
                            input: new InteractionInput
                            {
                                Name = "tenantId",
                                Label = "Target Tenant",
                                InputType = InputType.Choice,
                                Required = true,
                                Options = tenantChoices,
                                Value = selectedTenantId
                            },
                            cancellationToken: context.CancellationToken);

                        if (promptResponse.Canceled)
                        {
                            return CommandResults.Success();
                        }

                        if (!string.IsNullOrWhiteSpace(promptResponse.Data?.Value))
                        {
                            selectedTenantId = promptResponse.Data.Value;
                        }
                    }

                    using var contactChannel = GrpcChannel.ForAddress(contactUrl);
                    var contactClient = new ContactSeedGrpc.ContactSeedGrpcClient(contactChannel);

                    await contactClient.SeedCustomFieldsAsync(
                        new SeedCustomFieldsRequest { TenantId = selectedTenantId },
                        cancellationToken: context.CancellationToken);

                    var fakeContacts = GenerateFakeContacts(300);
                    var seedContactsRequest = new SeedContactsRequest { TenantId = selectedTenantId };
                    seedContactsRequest.Contacts.AddRange(fakeContacts);

                    var resp = await contactClient.SeedContactsAsync(seedContactsRequest, cancellationToken: context.CancellationToken);
                    return resp.Success
                        ? CommandResults.Success()
                        : CommandResults.Failure(resp.Message);
                }
                catch (Exception ex)
                {
                    return CommandResults.Failure(ex.Message);
                }
            },
            commandOptions: new CommandOptions
            {
                IconName = "BookContacts",
                IconVariant = IconVariant.Filled,
                Description = "Seeds 5 custom fields and 300 contacts generated with Bogus into a selected tenant."
            });

        // 3. Individual Seed Segments command on SegmentationService
        segmentResource.WithCommand(
            name: "seed-tenant-segments",
            displayName: "Seed Demo Segments",
            executeCommand: async context =>
            {
                var logger = context.Services.GetRequiredService<ILoggerFactory>().CreateLogger("SegmentSeeder");
                var interactionService = context.Services.GetService<IInteractionService>();

                try
                {
                    var tenantUrl = GetEndpointUrl(tenantResource);
                    var segmentUrl = GetEndpointUrl(segmentResource);

                    using var tenantChannel = GrpcChannel.ForAddress(tenantUrl);
                    var tenantClient = new TenantSeedGrpc.TenantSeedGrpcClient(tenantChannel);

                    var getTenantsResponse = await tenantClient.GetTenantsAsync(
                        new GetTenantsRequest(),
                        cancellationToken: context.CancellationToken);

                    var tenantChoices = getTenantsResponse.Tenants
                        .Select(t => new KeyValuePair<string, string>(t.TenantId, $"{t.Name} ({t.TenantId})"))
                        .ToList();

                    if (tenantChoices.Count == 0)
                    {
                        return CommandResults.Failure("No tenants found. Run 'Seed Demo Tenant' on TenantManagementService first.");
                    }

                    var selectedTenantId = tenantChoices[0].Key;

                    if (interactionService is not null && interactionService.IsAvailable)
                    {
                        var promptResponse = await interactionService.PromptInputAsync(
                            title: "Seed Segments",
                            message: "Select tenant to seed demo segments into:",
                            input: new InteractionInput
                            {
                                Name = "tenantId",
                                Label = "Target Tenant",
                                InputType = InputType.Choice,
                                Required = true,
                                Options = tenantChoices,
                                Value = selectedTenantId
                            },
                            cancellationToken: context.CancellationToken);

                        if (promptResponse.Canceled)
                        {
                            return CommandResults.Success();
                        }

                        if (!string.IsNullOrWhiteSpace(promptResponse.Data?.Value))
                        {
                            selectedTenantId = promptResponse.Data.Value;
                        }
                    }

                    using var segmentChannel = GrpcChannel.ForAddress(segmentUrl);
                    var segmentClient = new SegmentSeedGrpc.SegmentSeedGrpcClient(segmentChannel);

                    var resp = await segmentClient.SeedSegmentsAsync(
                        new SeedSegmentsRequest { TenantId = selectedTenantId },
                        cancellationToken: context.CancellationToken);

                    return resp.Success
                        ? CommandResults.Success()
                        : CommandResults.Failure(resp.Message);
                }
                catch (Exception ex)
                {
                    return CommandResults.Failure(ex.Message);
                }
            },
            commandOptions: new CommandOptions
            {
                IconName = "Filter",
                IconVariant = IconVariant.Filled,
                Description = "Seeds 3 predefined segments and calculates contact counts for a selected tenant."
            });

        return tenantResource;
    }

    private static string GetEndpointUrl(IResourceBuilder<ProjectResource> resource)
    {
        var endpoint = resource.GetEndpoint("http");
        return endpoint.Url;
    }

    private static List<SeedContactItem> GenerateFakeContacts(int count)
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

            // Ensure unique email addresses across the seeded dataset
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

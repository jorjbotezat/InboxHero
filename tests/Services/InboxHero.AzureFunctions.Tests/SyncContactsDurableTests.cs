namespace InboxHero.AzureFunctions.Tests;

public sealed class SyncContactsDurableTests
{
    private static readonly Uri DummyEsUri = new("http://localhost:9200");

    private static SyncContactsDurable CreateSut(ContactExport.ContactExportClient contactClient) =>
        new(contactClient, new ElasticsearchClient(DummyEsUri));

    [Fact]
    public void MapToContactSearchDocument_MapsAllStandardAndCustomFields()
    {
        var contactId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var createdAt = new DateTime(2026, 3, 15, 10, 30, 0, DateTimeKind.Utc);
        var modifiedAt = new DateTime(2026, 3, 16, 12, 0, 0, DateTimeKind.Utc);

        var response = new ContactResponse
        {
            Id = ByteString.CopyFrom(contactId.ToByteArray()),
            TenantId = ByteString.CopyFrom(tenantId.ToByteArray()),
            Email = "alice@acme.com",
            FirstName = "Alice",
            LastName = "Smith",
            PhoneNumber = "+15550199",
            Company = "Acme",
            JobTitle = "CTO",
            CreatedAt = createdAt.ToString("O"),
            LastModifiedAt = modifiedAt.ToString("O")
        };
        response.CustomStringFields["tier"] = "enterprise";
        response.CustomNumberFields["seats"] = 42.5;
        response.CustomDateFields["renewal_date"] = "2026-12-01T00:00:00Z";
        response.CustomDateFields["bad_date"] = "not-a-date";
        response.CustomBooleanFields["vip"] = true;

        var doc = SyncContactsDurable.MapToContactSearchDocument(response);

        doc.Id.Should().Be(contactId);
        doc.TenantId.Should().Be(tenantId);
        doc.Email.Should().Be("alice@acme.com");
        doc.FirstName.Should().Be("Alice");
        doc.LastName.Should().Be("Smith");
        doc.PhoneNumber.Should().Be("+15550199");
        doc.Company.Should().Be("Acme");
        doc.JobTitle.Should().Be("CTO");
        doc.CreatedAt.Should().Be(createdAt);
        doc.LastModifiedAt.Should().Be(modifiedAt);
        doc.CustomFields.Strings["tier"].Should().Be("enterprise");
        doc.CustomFields.Numbers["seats"].Should().Be(42.5);
        doc.CustomFields.Dates.Should().ContainKey("renewal_date");
        doc.CustomFields.Dates.Should().NotContainKey("bad_date");
        doc.CustomFields.Booleans["vip"].Should().BeTrue();
    }

    [Fact]
    public void MapToContactSearchDocument_OptionalFieldsAbsent_SetsNulls()
    {
        var contactId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var response = new ContactResponse
        {
            Id = ByteString.CopyFrom(contactId.ToByteArray()),
            TenantId = ByteString.CopyFrom(tenantId.ToByteArray()),
            Email = "minimal@acme.com"
        };

        var doc = SyncContactsDurable.MapToContactSearchDocument(response);

        doc.FirstName.Should().BeNull();
        doc.LastName.Should().BeNull();
        doc.PhoneNumber.Should().BeNull();
        doc.Company.Should().BeNull();
        doc.JobTitle.Should().BeNull();
        doc.LastModifiedAt.Should().BeNull();
    }

    [Fact]
    public async Task SyncContactsOrchestrator_WithRequestedTenant_SyncsSingleTenantOnly()
    {
        var tenantId = Guid.NewGuid().ToString();
        var context = Substitute.For<TaskOrchestrationContext>();
        context.CreateReplaySafeLogger(Arg.Any<string>()).Returns(NullLogger.Instance);
        context.CallActivityAsync<int>(nameof(SyncContactsDurable.SyncSingleTenantContactsGrpcActivity), tenantId, Arg.Any<TaskOptions?>())
            .Returns(Task.FromResult(25));

        var sut = CreateSut(Substitute.For<ContactExport.ContactExportClient>());
        var summary = await sut.SyncContactsOrchestrator(context, tenantId);

        summary.Should().Contain("25 contacts across 1 tenants");
        await context.DidNotReceive().CallActivityAsync<List<string>>(
            nameof(SyncContactsDurable.GetAllContactTenantsGrpcActivity),
            Arg.Any<object?>(),
            Arg.Any<TaskOptions?>());
    }

    [Fact]
    public async Task SyncContactsOrchestrator_WithoutRequestedTenant_FetchesAllTenantsAndFansOut()
    {
        var t1 = Guid.NewGuid().ToString();
        var t2 = Guid.NewGuid().ToString();
        var context = Substitute.For<TaskOrchestrationContext>();
        context.CreateReplaySafeLogger(Arg.Any<string>()).Returns(NullLogger.Instance);
        context.CallActivityAsync<List<string>>(nameof(SyncContactsDurable.GetAllContactTenantsGrpcActivity), Arg.Any<object?>(), Arg.Any<TaskOptions?>())
            .Returns(Task.FromResult(new List<string> { t1, t2 }));
        context.CallActivityAsync<int>(nameof(SyncContactsDurable.SyncSingleTenantContactsGrpcActivity), t1, Arg.Any<TaskOptions?>())
            .Returns(Task.FromResult(10));
        context.CallActivityAsync<int>(nameof(SyncContactsDurable.SyncSingleTenantContactsGrpcActivity), t2, Arg.Any<TaskOptions?>())
            .Returns(Task.FromResult(15));

        var sut = CreateSut(Substitute.For<ContactExport.ContactExportClient>());
        var summary = await sut.SyncContactsOrchestrator(context, null);

        summary.Should().Contain("25 contacts across 2 tenants");
    }

    [Fact]
    public async Task GetAllContactTenantsGrpcActivity_ReturnsParsedTenantIds()
    {
        var t1 = Guid.NewGuid();
        var t2 = Guid.NewGuid();
        var reply = new TenantsResponse();
        reply.TenantIds.Add(ByteString.CopyFrom(t1.ToByteArray()));
        reply.TenantIds.Add(ByteString.CopyFrom(t2.ToByteArray()));

        var contactClient = Substitute.For<ContactExport.ContactExportClient>();
        contactClient.GetTenantsAsync(
                Arg.Any<GetTenantsRequest>(),
                Arg.Any<GrpcMetadata>(),
                Arg.Any<DateTime?>(),
                Arg.Any<CancellationToken>())
            .Returns(new AsyncUnaryCall<TenantsResponse>(
                Task.FromResult(reply),
                Task.FromResult(new GrpcMetadata()),
                () => Status.DefaultSuccess,
                () => [],
                () => { }));

        var fnContext = Substitute.For<FunctionContext>();
        fnContext.CancellationToken.Returns(TestContext.Current.CancellationToken);

        var sut = CreateSut(contactClient);
        var tenants = await sut.GetAllContactTenantsGrpcActivity(null, fnContext);

        tenants.Should().BeEquivalentTo(t1.ToString(), t2.ToString());
    }

    [Fact]
    public async Task SyncSingleTenantContactsGrpcActivity_RpcException_ThrowsInvalidOperationException()
    {
        var tenantId = Guid.NewGuid().ToString();
        var contactClient = Substitute.For<ContactExport.ContactExportClient>();
        contactClient.StreamContacts(
                Arg.Any<StreamContactsRequest>(),
                Arg.Any<GrpcMetadata>(),
                Arg.Any<DateTime?>(),
                Arg.Any<CancellationToken>())
            .Returns(_ => throw new RpcException(new Status(StatusCode.Unavailable, "Service down")));

        var fnContext = Substitute.For<FunctionContext>();
        fnContext.CancellationToken.Returns(TestContext.Current.CancellationToken);

        var sut = CreateSut(contactClient);
        var act = () => sut.SyncSingleTenantContactsGrpcActivity(tenantId, fnContext);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage($"*{tenantId}*")
            .WithInnerException(typeof(RpcException));
    }
}

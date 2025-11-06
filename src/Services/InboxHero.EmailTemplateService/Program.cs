
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddSingleton<PublishDomainEventInterceptor>();

// SQL Server DbContext
builder.Services.AddDbContextPool<EmailTemplateDbContext>((sp, options) =>
{
    options.UseSqlServer(builder.Configuration.GetConnectionString("inboxHero-EmailTemplatesdb")!);
    options.AddInterceptors(sp.GetRequiredService<PublishDomainEventInterceptor>());
});

// Azure Blob Storage
builder.Services.AddSingleton(x =>
    new BlobServiceClient(builder.Configuration.GetConnectionString("inboxHero-Storage")));
builder.Services.AddScoped<ITemplateStorageService, AzureBlobTemplateStorage>();

builder.Services.AddEndpoints(typeof(IEmailTemplateServiceApiMarker));
builder.Services.AddMediatR(config => config.RegisterServicesFromAssembly(typeof(IEmailTemplateServiceApiMarker).Assembly));
builder.Services.AddScoped<ITemplateRepository, TemplateRepository>();

builder.Services.AddSingleton(_ => new OutboxEventTypeResolver());

builder.Services.AddHostedService(sp =>
    ActivatorUtilities.CreateInstance<KafkaOutboxEventsHandler>(
        sp, "template-events"));

builder.Services.AddOpenApi();

var app = builder.Build();

app.MapDefaultEndpoints();
app.MapEndpoints();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<EmailTemplateDbContext>();
    await dbContext.Database.MigrateAsync();
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.Run();

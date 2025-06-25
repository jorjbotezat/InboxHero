using InboxHero.ContactManagement.Infrastructure;
using InboxHero.ContactManagementApi;
using InboxHero.Shared.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddCosmosDbContext<ContactManagementDbContext>("cosmos", "InboxHero.ContactsApi"); // Registers CosmosClient as Singleton

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddEndpoints(typeof(IContactManagementApiMarker));


var app = builder.Build();

app.MapDefaultEndpoints();

app.MapEndpoints();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();


app.Run();

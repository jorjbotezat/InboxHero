using InboxHero.ContactManagement.Domain.ContactSchemaAggregate;

namespace InboxHero.ContactManagementApi.Infrastructure.DbContexts;

public sealed class ContactManagementDbContext(DbContextOptions<ContactManagementDbContext> options) : DbContext(options)
{
    public DbSet<Contact> Contacts { get; set; } = default!;
    public DbSet<ContactSchema> ContactSchemas { get; set; } = default!;
    public DbSet<ImportJob> ImportJobs { get; set; } = default!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultContainer("Contacts");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ContactManagementDbContext).Assembly);

        modelBuilder.ApplyConfiguration(new OutboxMessageEntityCosmosDbTypeConfiguration());

        base.OnModelCreating(modelBuilder);
    }
}

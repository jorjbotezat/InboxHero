namespace InboxHero.ContactManagementApi.Infrastructure.DbContexts;

public sealed class ContactManagementDbContext(DbContextOptions<ContactManagementDbContext> options) : DbContext(options)
{
    public DbSet<Contact> Contacts { get; set; } = default!;
    public DbSet<ContactSchema> ContactSchemas { get; set; } = default!;

    public IQueryable<Contact> ContactsForTenant(Guid tenantId) =>
        Contacts.WithTenantPartitionKey(this, tenantId).Where(c => c.TenantId == tenantId);

    public IQueryable<ContactSchema> ContactSchemasForTenant(Guid tenantId) =>
        ContactSchemas.WithTenantPartitionKey(this, tenantId).Where(s => s.TenantId == tenantId);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultContainer("Contacts");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ContactManagementDbContext).Assembly);

        modelBuilder.ApplyConfiguration(new OutboxMessageEntityCosmosDbTypeConfiguration());

        base.OnModelCreating(modelBuilder);
    }
}

namespace InboxHero.TenantManagementService.Infrastructure.DbContexts;

public sealed class TenantManagementDbContext(DbContextOptions<TenantManagementDbContext> options) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<TenantMembership> TenantMemberships => Set<TenantMembership>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Tenant configuration
        modelBuilder.Entity<Tenant>(t =>
        {
            t.ToTable("Tenants");
            t.HasKey(x => x.Id);

            // Id is supplied by the caller — not database-generated
            t.Property(x => x.Id).ValueGeneratedNever();
            t.Ignore(x => x.TenantId);  // self-referential (always equals Id), never queried
            t.Property(x => x.Name).IsRequired().HasMaxLength(200);
            t.Property(x => x.CreatedAt).IsRequired();
            t.Property(x => x.LastModifiedAt);
            t.Property(x => x.Version).IsConcurrencyToken();
            t.Ignore(x => x.Type);  // computed string property, not stored

            // One Tenant → many TenantMemberships (cascade delete)
            t.HasMany(x => x.Memberships)
             .WithOne(x => x.Tenant)
             .HasForeignKey(x => x.TenantId)
             .OnDelete(DeleteBehavior.Cascade);

            // Encapsulated collection — EF Core must use the backing field
            t.Navigation(x => x.Memberships).HasField("_memberships").UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        // Invitation configuration
        modelBuilder.Entity<Invitation>(entity =>
        {
            entity.HasKey(e => e.Id);

            // InviteeEmail is now EmailAddress value object
            entity.Property(e => e.InviteeEmail)
                .HasConversion(
                    v => v.Value,
                    v => new EmailAddress(v))
                .HasColumnName("InviteeEmail")
                .IsRequired()
                .HasMaxLength(256);

            entity.Property(e => e.Token)
                .IsRequired()
                .HasMaxLength(256);

            // Store Roles as JSON
            entity.Property(e => e.Roles)
                .HasConversion(
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => JsonSerializer.Deserialize<string[]>(v, (JsonSerializerOptions?)null) ?? Array.Empty<string>())
                .HasColumnType("nvarchar(max)")
                .Metadata.SetValueComparer(new ValueComparer<string[]>(
                    (a, b) => a != null && b != null && a.SequenceEqual(b),
                    a => a.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())),
                    a => a.ToArray()));

            // Ignore domain events (Invitation now extends Entity and implements IAggregateRoot)
            entity.Ignore(e => e.DomainEvents);

            entity.HasIndex(e => e.Token).IsUnique();
            entity.HasIndex(e => new { e.TenantId, e.InviteeEmail });
        });

        // TenantMembership configuration
        modelBuilder.Entity<TenantMembership>(entity =>
        {
            entity.HasKey(e => e.Id);

            entity.Property(e => e.UserId)
                .IsRequired()
                .HasMaxLength(256);

            // UserEmail is now EmailAddress value object
            entity.Property(e => e.UserEmail)
                .HasConversion(
                    v => v.Value,
                    v => new EmailAddress(v))
                .HasColumnName("UserEmail")
                .IsRequired()
                .HasMaxLength(256);

            // Store Roles as JSON
            entity.Property(e => e.Roles)
                .HasConversion(
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => JsonSerializer.Deserialize<string[]>(v, (JsonSerializerOptions?)null) ?? Array.Empty<string>())
                .HasColumnType("nvarchar(max)")
                .Metadata.SetValueComparer(new ValueComparer<string[]>(
                    (a, b) => a != null && b != null && a.SequenceEqual(b),
                    a => a.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())),
                    a => a.ToArray()));

            entity.HasIndex(e => new { e.TenantId, e.UserId }).IsUnique();
            entity.HasIndex(e => e.UserEmail);
        });
    }
}

using InboxHero.ContactManagement.Domain.ContactAggregate;
using Microsoft.EntityFrameworkCore;

namespace InboxHero.ContactManagement.Infrastructure
{
    public sealed class ContactManagementDbContext(DbContextOptions<ContactManagementDbContext> options) : DbContext(options)
    {
        public DbSet<Contact> Contacts { get; set;} = default!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.HasDefaultContainer("Contacts");

            modelBuilder.Entity<Contact>(entity =>
            {
                entity.HasKey(x => new { x.Id, x.TenantId});

                entity.HasPartitionKey(x => x.TenantId);

                entity.HasAlternateKey(x => new { x.TenantId, x.Email });

                entity.Property(c => c.Email)
                  .HasConversion(
                      v => v.Value, // Convert EmailAddress VO to string for storage
                      v => new EmailAddress(v)); // Convert string back to EmailAddress VO

                // Ensure other properties are mapped to JSON properties if necessary
                entity.Property(c => c.Id).ToJsonProperty("id");
                entity.Property(c => c.TenantId).ToJsonProperty("tenantId");
                entity.Property(c => c.Email).ToJsonProperty("email");
                entity.Property(c => c.FirstName).ToJsonProperty("firstName");
                entity.Property(c => c.LastName).ToJsonProperty("lastName");
                entity.Property(c => c.CreatedAt).ToJsonProperty("createdAt");
                entity.Property(c => c.UpdatedAt).ToJsonProperty("updatedAt");

            });  

            base.OnModelCreating(modelBuilder);
        }
    }
}

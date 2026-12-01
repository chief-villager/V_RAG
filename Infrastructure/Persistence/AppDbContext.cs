using Microsoft.EntityFrameworkCore;
using RAG.Domain;

namespace RAG.Infrastructure.Persistence
{
    public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
    {
        public DbSet<DocumentRecord> DocumentsRecords { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<DocumentRecord>(entity =>
            {
                // "DocumentId" isn't picked up as the key by convention (EF looks for
                // "Id" or "DocumentRecordId"), so set it explicitly.
                entity.HasKey(d => d.DocumentId);
                entity.Property(d => d.DocumentName).HasMaxLength(512);
                // SHA-256 as hex is always 64 characters.
                entity.Property(d => d.DocumentHash).HasMaxLength(64);
                // Hash lookups decide whether a file is already loaded; index them and
                // stop the same file from being recorded twice.
                entity.HasIndex(d => d.DocumentHash).IsUnique();
            });
        }

    }
}


using Microsoft.EntityFrameworkCore;
using static dmc_software.Models.Tables;

namespace dmc_software.DBContext
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options)
            : base(options)
        {
        }

        // Existing tables
        public DbSet<Roles> Roles { get; set; }
        public DbSet<ExternalType> ExternalTypes { get; set; }
        public DbSet<Departments> Departments { get; set; }
        public DbSet<Users> Users { get; set; }
        public DbSet<Actions> Actions { get; set; }
        public DbSet<Permissions> Permissions { get; set; }
        public DbSet<DocumentTypes> DocumentTypes { get; set; }

        // Document Control tables
        public DbSet<Folder> Folders { get; set; }
        public DbSet<Document> Documents { get; set; }
        public DbSet<DocumentFile> DocumentFiles { get; set; }
        public DbSet<DocumentRevision> DocumentRevisions { get; set; }
        public DbSet<Share> Shares { get; set; }
        public DbSet<DocumentReview> DocumentReviews { get; set; }
        public DbSet<DocumentAccess> DocumentAccess { get; set; }
        public DbSet<DocumentAcknowledgement> DocumentAcknowledgements { get; set; }
        public DbSet<Notification> Notifications { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }


        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Users
            modelBuilder.Entity<Users>()
                .HasIndex(x => x.Email).IsUnique();

            modelBuilder.Entity<Users>()
                .HasOne(x => x.Department)
                .WithMany()
                .HasForeignKey(x => x.DeptId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Users>()
                .HasOne(x => x.Role)
                .WithMany()
                .HasForeignKey(x => x.RoleId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Users>()
                .HasOne(x => x.ExternalType)
                .WithMany()
                .HasForeignKey(x => x.ExternalTypId)
                .OnDelete(DeleteBehavior.Restrict);


            // Folders
            modelBuilder.Entity<Folder>(entity =>
            {
                entity.HasKey(x => x.FolderId);

                entity.Property(x => x.FolderName)
                    .HasMaxLength(200)
                    .IsRequired();

                entity.HasOne<Folder>()
                    .WithMany()
                    .HasForeignKey(x => x.ParentFolderId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Users>()
                    .WithMany()
                    .HasForeignKey(x => x.CreatedBy)
                    .OnDelete(DeleteBehavior.Restrict);
            });


            // Documents
            modelBuilder.Entity<Document>(entity =>
            {
                entity.HasKey(x => x.DocumentId);

                entity.Property(x => x.DocumentName).HasMaxLength(200).IsRequired();
                entity.Property(x => x.DocumentCode).HasMaxLength(100).IsRequired();
                entity.Property(x => x.PsCode).HasMaxLength(9);
                entity.Property(x => x.Description).HasMaxLength(1000);
                entity.Property(x => x.Status).HasMaxLength(30).IsRequired();

                entity.HasIndex(x => x.DocumentCode).IsUnique();
                entity.HasIndex(x => x.PsCode).IsUnique();

                entity.HasOne<Departments>()
                    .WithMany()
                    .HasForeignKey(x => x.DeptId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Users>()
                    .WithMany()
                    .HasForeignKey(x => x.OwnerId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Folder>()
                    .WithMany()
                    .HasForeignKey(x => x.FolderId)
                    .OnDelete(DeleteBehavior.Restrict);
            });


            // DocumentFiles
            modelBuilder.Entity<DocumentFile>(entity =>
            {
                entity.HasKey(x => x.FileId);

                entity.Property(x => x.FileName).HasMaxLength(255).IsRequired();
                entity.Property(x => x.StorageKey).HasMaxLength(500).IsRequired();
                entity.Property(x => x.ContentType).HasMaxLength(100);

                entity.HasOne<Document>()
                    .WithMany()
                    .HasForeignKey(x => x.DocumentId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Folder>()
                    .WithMany()
                    .HasForeignKey(x => x.FolderId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Users>()
                    .WithMany()
                    .HasForeignKey(x => x.UploadedBy)
                    .OnDelete(DeleteBehavior.Restrict);
            });


            // DocumentRevisions
            modelBuilder.Entity<DocumentRevision>(entity =>
            {
                entity.HasKey(x => x.RevisionId);

                entity.Property(x => x.RevisionNumber)
                    .HasMaxLength(20)
                    .IsRequired();

                entity.Property(x => x.Status)
                    .HasMaxLength(30)
                    .IsRequired();

                entity.HasIndex(x => new { x.DocumentId, x.RevisionNumber })
                    .IsUnique();

                entity.HasOne<Document>()
                    .WithMany()
                    .HasForeignKey(x => x.DocumentId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<DocumentFile>()
                    .WithMany()
                    .HasForeignKey(x => x.FileId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Users>()
                    .WithMany()
                    .HasForeignKey(x => x.CreatedBy)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Users>()
                    .WithMany()
                    .HasForeignKey(x => x.ApprovedBy)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Users>()
                    .WithMany()
                    .HasForeignKey(x => x.PublishedBy)
                    .OnDelete(DeleteBehavior.Restrict);
            });


            modelBuilder.Entity<DocumentReview>(entity =>
            {
                entity.HasKey(x => x.ReviewId);
                entity.Property(x => x.ReviewText).HasMaxLength(2000).IsRequired();
                entity.Property(x => x.Status).HasMaxLength(30).IsRequired();
                entity.HasIndex(x => new { x.DocumentId, x.UserId, x.RevisionId }).IsUnique();
                entity.HasOne<Document>()
                    .WithMany()
                    .HasForeignKey(x => x.DocumentId)
                    .OnDelete(DeleteBehavior.Restrict);
                entity.HasOne<Users>()
                    .WithMany()
                    .HasForeignKey(x => x.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Shares
            modelBuilder.Entity<Share>(entity =>
            {
                entity.HasKey(x => x.ShareId);

                entity.ToTable(t =>
                {
                    t.HasCheckConstraint(
                        "CK_Shares_OneTarget",
                        "(FolderId IS NOT NULL AND DocumentId IS NULL) OR " +
                        "(FolderId IS NULL AND DocumentId IS NOT NULL)");

                    t.HasCheckConstraint(
                        "CK_Shares_DownloadRequiresView",
                        "CanDownload = 0 OR CanView = 1");
                });

                entity.HasOne<Folder>()
                    .WithMany()
                    .HasForeignKey(x => x.FolderId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Document>()
                    .WithMany()
                    .HasForeignKey(x => x.DocumentId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Users>()
                    .WithMany()
                    .HasForeignKey(x => x.SharedBy)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne<Users>()
                    .WithMany()
                    .HasForeignKey(x => x.SharedWithUserId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<DocumentAcknowledgement>(entity =>
            {
                entity.HasKey(x => x.AcknowledgementId);
                entity.Property(x => x.Status).HasMaxLength(20).IsRequired();
                entity.Property(x => x.RevisionNumber).HasMaxLength(20);
                entity.HasIndex(x => new { x.DocumentId, x.RevisionId, x.RecipientUserId }).IsUnique();
            });

            modelBuilder.Entity<DocumentAccess>(entity =>
            {
                entity.HasKey(x => x.AccessId);
                entity.Property(x => x.Scope).HasMaxLength(20).IsRequired();
                entity.Property(x => x.ActionName).HasMaxLength(30).IsRequired();
                entity.HasIndex(x => new { x.UserId, x.Scope, x.TargetId, x.ActionName })
                    .IsUnique();
            });

            modelBuilder.Entity<Notification>(entity =>
            {
                entity.HasKey(x => x.NotificationId);
                entity.Property(x => x.Title).HasMaxLength(200).IsRequired();
                entity.Property(x => x.Message).HasMaxLength(1000).IsRequired();
                entity.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAt });
                entity.HasOne<Users>()
                    .WithMany()
                    .HasForeignKey(x => x.UserId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
        }
    }
}

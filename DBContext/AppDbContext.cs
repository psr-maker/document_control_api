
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

        public DbSet<Roles> Roles { get; set; }
        public DbSet<ExternalType> ExternalTypes { get; set; }
        public DbSet<Departments> Departments { get; set; }
        public DbSet<Users> Users { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<Roles>()
                .HasIndex(x => x.RoleId).IsUnique();

            modelBuilder.Entity<ExternalType>()
                .HasIndex(x => x.ExternalTypId).IsUnique();

            modelBuilder.Entity<Departments>()
                .HasIndex(x => x.DeptId).IsUnique();

            modelBuilder.Entity<Users>()
                .HasIndex(x => x.UserId).IsUnique();

            modelBuilder.Entity<Users>()
                .HasIndex(x => x.Email).IsUnique();

            modelBuilder.Entity<Users>()
                .HasOne(x => x.Department)
                .WithMany()
                .HasForeignKey(x => x.DeptId)
                .HasPrincipalKey(x => x.DeptId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Users>()
                .HasOne(x => x.Role)
                .WithMany()
                .HasForeignKey(x => x.RoleId)
                .HasPrincipalKey(x => x.RoleId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Users>()
                .HasOne(x => x.ExternalType)
                .WithMany()
                .HasForeignKey(x => x.ExternalTypId)
                .HasPrincipalKey(x => x.ExternalTypId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}

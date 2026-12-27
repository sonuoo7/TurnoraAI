using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Turnora.Identity.Domain;

namespace Turnora.Identity.Infrastructure;

public sealed class IdentityDb(DbContextOptions<IdentityDb> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var users = model.Entity<User>();
        users.HasIndex(x => x.NormalizedEmail).IsUnique();
        users.Property(x => x.FailedLogins);
        users.Property(x => x.LockedUntil);
        users.ToTable("Users", t => t.HasCheckConstraint("CK_Users_Email", "length(Email) BETWEEN 1 AND 254"));
        var roles = model.Entity<Role>();
        roles.ToTable("Roles", t => t.HasCheckConstraint("CK_Roles_Name", "Name IN ('Owner','Operator','Customer')"));
        roles.HasKey(x => x.Name);
        roles.HasData(new Role { Name = "Owner" }, new Role { Name = "Operator" }, new Role { Name = "Customer" });
        var memberships = model.Entity<UserRole>();
        memberships.HasKey(x => new { x.BusinessId, x.UserId });
        memberships.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        memberships.HasOne<Role>().WithMany().HasForeignKey(x => x.RoleName);
        var tokens = model.Entity<RefreshToken>();
        tokens.HasKey(x => x.Hash);
        tokens.ToTable("RefreshTokens", t => t.HasCheckConstraint("CK_Refresh_Hash", "length(Hash) = 64"));
        tokens.HasIndex(x => x.FamilyId);
        tokens.HasOne<UserRole>().WithMany().HasForeignKey(x => new { x.BusinessId, x.UserId });
        model.Entity<LoginAttempt>().ToTable("LoginAttempts").HasIndex(x => new { x.UserId, x.At });
        model.Entity<SecurityAudit>().ToTable("SecurityAudits").HasIndex(x => new { x.BusinessId, x.At });
    }
}

public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<IdentityDb>
{
    public IdentityDb CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<IdentityDb>().UseSqlite("Data Source=identity.design.db").Options);
}

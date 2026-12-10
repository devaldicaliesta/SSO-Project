using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SSO.Domain.Auditing;
using SSO.Domain.Identity;
using SSO.Domain.Rbac;

namespace SSO.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context for the SSO master tier. Extends
/// <see cref="IdentityDbContext{TUser,TRole,TKey}"/> (so all ASP.NET Core Identity
/// tables come for free) and adds the RBAC (permissions, menus, overrides) and
/// activity-monitoring (audit) aggregates. Entity shaping lives in
/// <c>IEntityTypeConfiguration</c> classes applied from this assembly.
/// </summary>
public class SsoDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>, IDataProtectionKeyContext
{
    /// <summary>
    /// All tables live in their own schema. Supabase publishes the <c>public</c> schema
    /// through its Data API, so keeping identity data out of it means it is never
    /// reachable with the project's anon key.
    /// </summary>
    public const string Schema = "sso";

    public SsoDbContext(DbContextOptions<SsoDbContext> options) : base(options) { }

    /// <summary>Shared Npgsql setup for the runtime registration and the design-time factory.</summary>
    public static DbContextOptionsBuilder UsePostgres(DbContextOptionsBuilder options, string connectionString) =>
        options.UseNpgsql(connectionString, npgsql => npgsql
            .MigrationsAssembly(typeof(SsoDbContext).Assembly.FullName)
            .MigrationsHistoryTable("__EFMigrationsHistory", Schema));

    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<UserPermission> UserPermissions => Set<UserPermission>();
    public DbSet<Menu> Menus => Set<Menu>();
    public DbSet<PasswordHistory> PasswordHistories => Set<PasswordHistory>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);
        base.OnModelCreating(builder); // configures the Identity schema first
        builder.ApplyConfigurationsFromAssembly(typeof(SsoDbContext).Assembly);
    }
}

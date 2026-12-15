using KurumsalSignage.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KurumsalSignage.Infrastructure.Persistence;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", table =>
            table.HasCheckConstraint("ck_users_username_lower", "username = lower(username)"));

        builder.HasKey(user => user.Id).HasName("pk_users");
        builder.Property(user => user.Id).HasColumnName("id");
        builder.Property(user => user.Username)
            .HasColumnName("username")
            .HasMaxLength(User.UsernameMaxLength)
            .IsRequired();
        builder.Property(user => user.DisplayName)
            .HasColumnName("display_name")
            .HasMaxLength(User.DisplayNameMaxLength)
            .IsRequired();
        builder.Property(user => user.PasswordHash).HasColumnName("password_hash").IsRequired();
        builder.Property(user => user.Role)
            .HasColumnName("role")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(user => user.IsActive).HasColumnName("is_active").IsRequired();
        builder.Property(user => user.MustChangePassword).HasColumnName("must_change_password").IsRequired();
        builder.Property(user => user.AccessFailedCount).HasColumnName("access_failed_count").IsRequired();
        builder.Property(user => user.LockoutEndUtc).HasColumnName("lockout_end_utc");
        builder.Property(user => user.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();

        builder.HasIndex(user => user.Username).IsUnique().HasDatabaseName("ux_users_username");
    }
}

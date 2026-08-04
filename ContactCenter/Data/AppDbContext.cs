using ContactCenter.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ContactCenter.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<User, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<Call> Calls => Set<Call>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(token => token.Id);

            entity.Property(token => token.TokenHash)
                .IsRequired();

            entity.Property(token => token.CreatedAt)
                .HasDefaultValueSql("NOW()");

            entity.HasIndex(token => token.TokenHash)
                .IsUnique();

            entity.HasIndex(token => new
            {
                token.UserId,
                token.ExpiresAt
            });

            entity.HasOne(token => token.User)
                .WithMany()
                .HasForeignKey(token => token.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Call>(entity =>
        {
            entity.ToTable("Calls");

            entity.HasKey(call => call.Id);

            entity.Property(call => call.AgentExtension)
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(call => call.PhoneNumber)
                .HasMaxLength(50)
                .IsRequired();

            entity.Property(call => call.DialedNumber)
                .HasMaxLength(50)
                .IsRequired();

            entity.Property(call => call.Direction)
                .HasMaxLength(20)
                .HasDefaultValue("Outbound")
                .IsRequired();

            entity.Property(call => call.Status)
                .HasMaxLength(30)
                .HasDefaultValue("Pending")
                .IsRequired();

            entity.Property(call => call.AsteriskResponse)
                .HasColumnType("text");

            entity.Property(call => call.ErrorMessage)
                .HasColumnType("text");

            entity.Property(call => call.CreatedAt)
                .HasDefaultValueSql("NOW()");

            entity.HasIndex(call => call.Status);

            entity.HasIndex(call => call.CreatedAt);

            entity.HasIndex(call => call.AgentExtension);
        });
    }
}
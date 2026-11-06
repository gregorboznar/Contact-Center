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

    public DbSet<CallTranscription> CallTranscriptions => Set<CallTranscription>();

    public DbSet<SmsMessage> SmsMessages => Set<SmsMessage>();

    public DbSet<InboundSmsMessage> InboundSmsMessages => Set<InboundSmsMessage>();

    public DbSet<ContactCenterSettings> ContactCenterSettings => Set<ContactCenterSettings>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ContactCenterSettings>(entity =>
        {
            entity.ToTable("ContactCenterSettings");

            entity.HasKey(settings => settings.Id);

            entity.Property(settings => settings.Id)
                .ValueGeneratedNever();

            entity.Property(settings => settings.SipExtension)
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(settings => settings.DialPrefix)
                .HasMaxLength(5)
                .IsRequired();

            entity.Property(settings => settings.RecordingRetentionDays)
                .IsRequired();

            entity.Property(settings => settings.TranscriptionEnabled)
                .IsRequired();

            entity.Property(settings => settings.UpdatedAt)
                .HasDefaultValueSql("NOW()");
        });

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

            entity.Property(call => call.Notes)
                .HasColumnType("text");

            entity.Property(call => call.Disposition)
                .HasMaxLength(50);

            entity.Property(call => call.AsteriskUniqueId)
                .HasMaxLength(100);

            entity.Property(call => call.RecordingFileName)
                .HasMaxLength(255);

            entity.Property(call => call.CreatedAt)
                .HasDefaultValueSql("NOW()");

            entity.HasIndex(call => call.Status);
            entity.HasIndex(call => call.CreatedAt);
            entity.HasIndex(call => call.AgentExtension);

            entity.HasIndex(call => call.AsteriskUniqueId);
        });

        builder.Entity<CallTranscription>(entity =>
        {
            entity.ToTable("CallTranscriptions", table =>
                table.HasCheckConstraint(
                    "CK_CallTranscriptions_Status",
                    "\"Status\" IN ('Pending', 'Processing', 'Completed', 'Failed', 'NoAudio')"));

            entity.HasKey(transcription => transcription.Id);

            entity.Property(transcription => transcription.Status)
                .HasMaxLength(20)
                .HasDefaultValue(CallTranscriptionStatuses.Pending)
                .IsRequired();

            entity.Property(transcription => transcription.Text)
                .HasColumnType("text");

            entity.Property(transcription => transcription.Provider)
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(transcription => transcription.Language)
                .HasMaxLength(20);

            entity.Property(transcription => transcription.ErrorMessage)
                .HasColumnType("text");

            entity.Property(transcription => transcription.CreatedAt)
                .HasDefaultValueSql("NOW()");

            entity.HasIndex(transcription => transcription.CallId)
                .IsUnique();

            entity.HasIndex(transcription => new
            {
                transcription.Status,
                transcription.CreatedAt
            });

            entity.HasOne(transcription => transcription.Call)
                .WithOne(call => call.Transcription)
                .HasForeignKey<CallTranscription>(transcription => transcription.CallId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<SmsMessage>(entity =>
        {
            entity.ToTable("SmsMessages");

            entity.HasKey(sms => sms.Id);

            entity.Property(sms => sms.PhoneNumber)
                .HasMaxLength(20)
                .IsRequired();

            entity.Property(sms => sms.Message)
                .HasMaxLength(300)
                .IsRequired();

            entity.Property(sms => sms.Status)
                .HasMaxLength(20)
                .HasDefaultValue("Pending")
                .IsRequired();

            entity.Property(sms => sms.ProviderMessageId)
                .HasMaxLength(100);

            entity.Property(sms => sms.ProviderResponse)
                .HasColumnType("text");

            entity.Property(sms => sms.ErrorMessage)
                .HasColumnType("text");

            entity.Property(sms => sms.CreatedAt)
                .HasDefaultValueSql("NOW()");

            entity.Property(sms => sms.GsmPort)
                .HasDefaultValue(1);

            entity.HasIndex(sms => sms.ProviderMessageId)
                .IsUnique()
                .HasFilter("\"ProviderMessageId\" IS NOT NULL");

            entity.HasIndex(sms => sms.Status);

            entity.HasIndex(sms => sms.CreatedAt);

            entity.HasIndex(sms => new { sms.Status, sms.CreatedAt });

            entity.HasIndex(sms => new { sms.Status, sms.SentToGatewayAt });
        });

        builder.Entity<InboundSmsMessage>(entity =>
        {
            entity.ToTable("InboundSmsMessages");

            entity.HasKey(sms => sms.Id);

            entity.Property(sms => sms.ExternalMessageId)
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(sms => sms.Sender)
                .HasMaxLength(50)
                .IsRequired();

            entity.Property(sms => sms.Content)
                .HasColumnType("text")
                .IsRequired();

            entity.Property(sms => sms.RawContent)
                .HasColumnType("text");

            entity.Property(sms => sms.SmsCenter)
                .HasMaxLength(100);

            entity.Property(sms => sms.RawProviderEvent)
                .HasColumnType("text")
                .IsRequired();

            entity.Property(sms => sms.CreatedAt)
                .HasDefaultValueSql("NOW()");

            entity.Property(sms => sms.IsRead)
                .HasDefaultValue(false);

            entity.HasIndex(sms => sms.ReceivedAt);

            entity.HasIndex(sms => sms.IsRead);

            entity.HasIndex(sms => new
            {
                sms.ExternalMessageId,
                sms.Sender,
                sms.ReceivedAt,
                sms.Index
            })
                .IsUnique();
        });
    }
}

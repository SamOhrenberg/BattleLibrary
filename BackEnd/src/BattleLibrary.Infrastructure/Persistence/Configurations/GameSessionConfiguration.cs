using BattleLibrary.Domain.Accounts;
using BattleLibrary.Domain.Games;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BattleLibrary.Infrastructure.Persistence.Configurations;

public sealed class GameSessionConfiguration : IEntityTypeConfiguration<GameSession>
{
    public void Configure(EntityTypeBuilder<GameSession> builder)
    {
        builder.Property(s => s.Status).HasConversion<int>();
        builder.Property(s => s.Name).HasMaxLength(120);
        builder.Property(s => s.GameSystemKey).HasMaxLength(100);
        builder.Property(s => s.BattleSize).HasMaxLength(50);
        builder.HasIndex(s => s.CreatedByUserId);

        builder.HasMany(s => s.Participants)
            .WithOne(p => p.GameSession)
            .HasForeignKey(p => p.GameSessionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class GameParticipantConfiguration : IEntityTypeConfiguration<GameParticipant>
{
    public void Configure(EntityTypeBuilder<GameParticipant> builder)
    {
        builder.Property(p => p.Status).HasConversion<int>();
        builder.Property(p => p.FactionName).HasMaxLength(200);
        builder.Property(p => p.Mission).HasMaxLength(120);
        builder.Property(p => p.GuestName).HasMaxLength(60);

        // One seat per user per session; guests (null user) are not constrained.
        builder.HasIndex(p => new { p.GameSessionId, p.UserId }).IsUnique();
        builder.HasIndex(p => p.UserId);

        builder.HasOne(p => p.User)
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Cascade);

        // Per-player play state lives as JSON on the row; nested collections keep
        // their own stable ids so the API can target a single unit or action.
        builder.OwnsMany(p => p.Units, u =>
        {
            u.ToJson();
            u.OwnsOne(x => x.Datasheet, DatasheetMapping.Nested);
            u.OwnsMany(x => x.Enhancements);
            u.OwnsMany(x => x.Statuses);
        });
        builder.OwnsMany(p => p.Bonuses, b => b.ToJson());
        builder.OwnsMany(p => p.Detachments, d => d.ToJson());
        builder.OwnsMany(p => p.Actions, a => a.ToJson());
        builder.OwnsMany(p => p.Rounds, r =>
        {
            r.ToJson();
            r.OwnsMany(x => x.Primaries);
            r.OwnsMany(x => x.Secondaries);
            r.OwnsMany(x => x.Turns);
        });
    }
}

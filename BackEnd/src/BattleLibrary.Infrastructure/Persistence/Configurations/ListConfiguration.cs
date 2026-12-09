using BattleLibrary.Domain.Accounts;
using BattleLibrary.Domain.Lists;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BattleLibrary.Infrastructure.Persistence.Configurations;

public sealed class ArmyListConfiguration : IEntityTypeConfiguration<ArmyList>
{
    public void Configure(EntityTypeBuilder<ArmyList> builder)
    {
        builder.Property(l => l.Name).IsRequired().HasMaxLength(120);
        builder.Property(l => l.GameSystemKey).IsRequired().HasMaxLength(100);
        builder.Property(l => l.FactionName).HasMaxLength(200);
        builder.OwnsMany(l => l.Detachments, x => x.ToJson());
        builder.Property(l => l.Notes).HasMaxLength(4000);
        builder.HasIndex(l => l.UserId);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(l => l.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // A uuid[]: deleting a pack takes it out of these in code, not by foreign key.
        builder.Property(l => l.RulesPackIds);
        builder.Property(l => l.GameMode).HasMaxLength(40);

        builder.HasMany(l => l.Entries)
            .WithOne(e => e.ArmyList)
            .HasForeignKey(e => e.ArmyListId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(l => l.Forces)
            .WithOne(f => f.ArmyList)
            .HasForeignKey(f => f.ArmyListId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ListForceConfiguration : IEntityTypeConfiguration<ListForce>
{
    public void Configure(EntityTypeBuilder<ListForce> builder)
    {
        builder.Property(f => f.Name).HasMaxLength(200);
        builder.HasIndex(f => f.ArmyListId);
    }
}

public sealed class ListEntryConfiguration : IEntityTypeConfiguration<ListEntry>
{
    public void Configure(EntityTypeBuilder<ListEntry> builder)
    {
        builder.Property(e => e.Name).IsRequired().HasMaxLength(200);
        builder.Property(e => e.Wargear).HasMaxLength(2000);
        builder.Property(e => e.Notes).HasMaxLength(2000);
        builder.Ignore(e => e.Cost);
        builder.OwnsMany(e => e.Enhancements, x => x.ToJson());
        builder.OwnsOne(e => e.Datasheet, DatasheetMapping.Configure);
        builder.HasIndex(e => e.ArmyListId);
        builder.HasIndex(e => e.ListForceId);
    }
}

public sealed class LoadoutPresetConfiguration : IEntityTypeConfiguration<LoadoutPreset>
{
    public void Configure(EntityTypeBuilder<LoadoutPreset> builder)
    {
        builder.Property(p => p.GameSystemKey).IsRequired().HasMaxLength(100);
        builder.Property(p => p.Name).IsRequired().HasMaxLength(80);
        builder.Property(p => p.UnitName).IsRequired().HasMaxLength(200);
        builder.Property(p => p.Wargear).HasMaxLength(2000);
        builder.Property(p => p.Notes).HasMaxLength(2000);
        builder.OwnsMany(p => p.Enhancements, x => x.ToJson());
        builder.OwnsOne(p => p.Datasheet, DatasheetMapping.Configure);
        builder.HasIndex(p => new { p.UserId, p.GameSystemKey });

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
public sealed class RulesPackConfiguration : IEntityTypeConfiguration<RulesPack>
{
    public void Configure(EntityTypeBuilder<RulesPack> builder)
    {
        builder.Property(p => p.GameSystemKey).IsRequired().HasMaxLength(100);
        builder.Property(p => p.Name).IsRequired().HasMaxLength(120);
        builder.Property(p => p.Legend).HasMaxLength(400);
        builder.OwnsOne(p => p.Source, s => s.ToJson());
        builder.OwnsMany(p => p.Detachments, d =>
        {
            d.ToJson();
            d.OwnsOne(x => x.Source);
        });
        builder.OwnsMany(p => p.Rules, r =>
        {
            r.ToJson();
            r.OwnsMany(x => x.Rows);
            r.OwnsOne(x => x.Source);
        });
        builder.OwnsMany(p => p.Stratagems, s =>
        {
            s.ToJson();
            s.OwnsOne(x => x.Source);
        });
        builder.OwnsMany(p => p.Enhancements, e =>
        {
            e.ToJson();
            e.OwnsOne(x => x.Source);
        });
        builder.OwnsMany(p => p.Checklist, c => c.ToJson());
        builder.HasIndex(p => new { p.UserId, p.GameSystemKey });

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class GameSystemConfiguration : IEntityTypeConfiguration<GameSystem>
{
    public void Configure(EntityTypeBuilder<GameSystem> builder)
    {
        builder.Property(s => s.Key).IsRequired().HasMaxLength(100);
        builder.Property(s => s.Name).IsRequired().HasMaxLength(60);
        builder.Property(s => s.UnitLabel).IsRequired().HasMaxLength(30);
        builder.Property(s => s.UnitsLabel).IsRequired().HasMaxLength(30);
        builder.Property(s => s.EnhancementLabel).IsRequired().HasMaxLength(30);
        builder.Property(s => s.EnhancementsLabel).IsRequired().HasMaxLength(30);
        builder.Property(s => s.DetachmentLabel).IsRequired().HasMaxLength(30);
        builder.OwnsMany(s => s.WeaponTypes, w => w.ToJson());
        builder.OwnsMany(s => s.BattleSizes, b => b.ToJson());
        builder.HasIndex(s => s.Key).IsUnique();
    }
}

// A datasheet is one JSON document; its lists nest inside it.
internal static class DatasheetMapping
{
    public static void Configure<TOwner>(OwnedNavigationBuilder<TOwner, Datasheet> d)
        where TOwner : class
    {
        d.ToJson();
        Nested(d);
    }

    // For a datasheet nested inside another JSON document.
    public static void Nested<TOwner>(OwnedNavigationBuilder<TOwner, Datasheet> d)
        where TOwner : class
    {
        d.Ignore(x => x.IsEmpty);
        d.OwnsMany(x => x.StatLines, l => l.OwnsMany(x => x.Stats));
        d.OwnsMany(x => x.Abilities);
        d.OwnsMany(x => x.Weapons, w => w.OwnsMany(x => x.Stats));
    }
}

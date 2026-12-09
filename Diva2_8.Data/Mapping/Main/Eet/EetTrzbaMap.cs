using Diva2.Core.Main.Eet;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Diva2.Data.Mapping.Main.Eet;

internal sealed class EetTrzbaMap : IEntityTypeConfiguration<EetTrzba>
{
    public void Configure(EntityTypeBuilder<EetTrzba> builder)
    {
        builder.ToTable("spin_eet_trzba");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Eic).HasMaxLength(12).IsRequired();
        builder.Property(x => x.IdPokl).HasMaxLength(20).IsRequired();
        builder.Property(x => x.PoradCis).HasMaxLength(25).IsRequired();
        builder.Property(x => x.CelkTrzba).HasPrecision(12, 2);
        builder.Property(x => x.UrcenoCerpZuct).HasPrecision(12, 2);
        builder.Property(x => x.CerpZuct).HasPrecision(12, 2);
        builder.Property(x => x.Prostredi).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Stav).HasConversion<int>();
        builder.Property(x => x.Pok).HasMaxLength(39);
        builder.Property(x => x.Uuid).HasMaxLength(36);
        builder.Property(x => x.Error).HasMaxLength(2000);
        builder.Property(x => x.Varovani).HasMaxLength(2000);
        builder.HasIndex(x => x.TransakceId);
        builder.HasIndex(x => new { x.Stav, x.LastAttemptAt });
    }
}

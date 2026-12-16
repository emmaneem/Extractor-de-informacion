using Microsoft.EntityFrameworkCore;

namespace PortalRH.Web.Datos;

public class PortalDbContext(DbContextOptions<PortalDbContext> options) : DbContext(options)
{
    public DbSet<Candidato> Candidatos => Set<Candidato>();
    public DbSet<Documento> Documentos => Set<Documento>();
    public DbSet<DocumentoContenido> DocumentosContenido => Set<DocumentoContenido>();
    public DbSet<UsuarioRH> UsuariosRH => Set<UsuarioRH>();
    public DbSet<RegistroBitacora> Bitacora => Set<RegistroBitacora>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema("rh");

        b.Entity<Candidato>(e =>
        {
            e.ToTable("Candidatos");
            e.Property(x => x.NombreCompleto).HasMaxLength(150).IsRequired();
            e.Property(x => x.WhatsApp).HasMaxLength(15).IsRequired().IsUnicode(false);
            e.Property(x => x.Correo).HasMaxLength(254).IsRequired();
            e.Property(x => x.Vacante).HasMaxLength(150).IsRequired();
            e.Property(x => x.TokenHash).HasMaxLength(32).IsFixedLength().IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.Property(x => x.AvisoVersion).HasMaxLength(50);
            e.Property(x => x.Nombres).HasMaxLength(80);
            e.Property(x => x.ApellidoPaterno).HasMaxLength(80);
            e.Property(x => x.ApellidoMaterno).HasMaxLength(80);
            e.Property(x => x.Curp).HasMaxLength(18).IsFixedLength().IsUnicode(false);
            e.Property(x => x.Rfc).HasMaxLength(13).IsFixedLength();
            e.Property(x => x.Nss).HasMaxLength(11).IsFixedLength().IsUnicode(false);
            e.HasIndex(x => x.Estado);
            e.HasMany(x => x.Documentos).WithOne(x => x.Candidato!)
                .HasForeignKey(x => x.CandidatoId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Documento>(e =>
        {
            e.ToTable("Documentos");
            e.HasIndex(x => new { x.CandidatoId, x.Tipo }).IsUnique();
            e.Property(x => x.NombreOriginal).HasMaxLength(255).IsRequired();
            e.Property(x => x.TipoContenido).HasMaxLength(100).IsRequired().IsUnicode(false);
            e.Property(x => x.Extension).HasMaxLength(10).IsRequired().IsUnicode(false);
            e.Property(x => x.Sha256).HasMaxLength(64).IsFixedLength().IsUnicode(false);
            e.Property(x => x.MotivoRechazo).HasMaxLength(500);
            e.HasOne(x => x.Contenido).WithOne()
                .HasForeignKey<DocumentoContenido>(x => x.DocumentoId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<DocumentoContenido>(e =>
        {
            e.ToTable("DocumentosContenido");
            e.HasKey(x => x.DocumentoId);
            e.Property(x => x.Datos).IsRequired(); // varbinary(max)
        });

        b.Entity<UsuarioRH>(e =>
        {
            e.ToTable("UsuariosRH");
            e.Property(x => x.Usuario).HasMaxLength(50).IsRequired();
            e.HasIndex(x => x.Usuario).IsUnique();
            e.Property(x => x.Nombre).HasMaxLength(100).IsRequired();
            e.Property(x => x.HashContrasena).HasMaxLength(200).IsRequired().IsUnicode(false);
            e.Property(x => x.SelloSeguridad).HasMaxLength(36).IsRequired().IsUnicode(false);
        });

        b.Entity<RegistroBitacora>(e =>
        {
            e.ToTable("Bitacora");
            e.Property(x => x.UsuarioRH).HasMaxLength(50);
            e.Property(x => x.Accion).HasMaxLength(60).IsRequired();
            e.Property(x => x.Detalle).HasMaxLength(500);
            e.Property(x => x.Ip).HasMaxLength(45).IsUnicode(false);
            e.HasIndex(x => x.FechaUtc);
            e.HasIndex(x => x.CandidatoId);
        });

        // Todas las fechas se guardan en UTC; al leerlas se marcan como UTC.
        foreach (var entidad in b.Model.GetEntityTypes())
        {
            foreach (var propiedad in entidad.GetProperties())
            {
                if (propiedad.ClrType == typeof(DateTime))
                    propiedad.SetValueConverter(ConvertidorUtc.Obligatorio);
                else if (propiedad.ClrType == typeof(DateTime?))
                    propiedad.SetValueConverter(ConvertidorUtc.Opcional);
            }
        }
    }
}

internal static class ConvertidorUtc
{
    public static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime> Obligatorio =
        new(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    public static readonly Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime?, DateTime?> Opcional =
        new(v => v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);
}

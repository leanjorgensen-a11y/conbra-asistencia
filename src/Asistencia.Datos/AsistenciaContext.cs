using Asistencia.Datos.Entidades;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Datos;

public class AsistenciaContext(DbContextOptions<AsistenciaContext> options) : IdentityDbContext<Usuario>(options)
{
    public DbSet<Reloj> Relojes => Set<Reloj>();
    public DbSet<Empleado> Empleados => Set<Empleado>();
    public DbSet<Seccion> Secciones => Set<Seccion>();
    public DbSet<UsuarioFoto> UsuarioFotos => Set<UsuarioFoto>();
    public DbSet<RegistroAuditoria> Auditoria => Set<RegistroAuditoria>();
    public DbSet<Importacion> Importaciones => Set<Importacion>();
    public DbSet<FichadaOriginal> FichadasOriginales => Set<FichadaOriginal>();
    public DbSet<FichadaRechazada> FichadasRechazadas => Set<FichadaRechazada>();
    public DbSet<FichadaEmpleado> Fichadas => Set<FichadaEmpleado>();
    public DbSet<FichadaCronos> FichadasCronos => Set<FichadaCronos>();
    public DbSet<FichadaUnificada> FichadasUnificadas => Set<FichadaUnificada>();
    public DbSet<FichadaAjuste> FichadasAjustes => Set<FichadaAjuste>();
    public DbSet<NovedadHoraria> NovedadesHorarias => Set<NovedadHoraria>();
    public DbSet<FichadaEfectiva> FichadasEfectivas => Set<FichadaEfectiva>();
    public DbSet<Parametro> Parametros => Set<Parametro>();
    public DbSet<InformeProgramado> InformesProgramados => Set<InformeProgramado>();
    public DbSet<CorreoEnviado> CorreosEnviados => Set<CorreoEnviado>();
    public DbSet<Concepto> Conceptos => Set<Concepto>();
    public DbSet<Horario> Horarios => Set<Horario>();
    public DbSet<Jornada> Jornadas => Set<Jornada>();
    public DbSet<EmpleadoHorario> EmpleadoHorarios => Set<EmpleadoHorario>();
    public DbSet<EmpleadoReloj> EmpleadoRelojes => Set<EmpleadoReloj>();
    public DbSet<RelojEnrolado> RelojEnrolados => Set<RelojEnrolado>();
    public DbSet<RelojBloqueo> RelojBloqueos => Set<RelojBloqueo>();
    public DbSet<EmpleadoBloqueo> EmpleadoBloqueos => Set<EmpleadoBloqueo>();
    public DbSet<EmpleadoReduccion> EmpleadoReducciones => Set<EmpleadoReduccion>();
    public DbSet<RelojTarjeta> RelojTarjetas => Set<RelojTarjeta>();
    public DbSet<RelojAcceso> RelojAccesos => Set<RelojAcceso>();
    public DbSet<RelojCaida> RelojCaidas => Set<RelojCaida>();
    public DbSet<RelojAjuste> RelojAjustes => Set<RelojAjuste>();
    public DbSet<RelojCopia> RelojCopias => Set<RelojCopia>();
    public DbSet<Respaldo> Respaldos => Set<Respaldo>();
    public DbSet<Latido> Latidos => Set<Latido>();
    public DbSet<CorteServidor> CortesServidor => Set<CorteServidor>();
    public DbSet<PlantillaBiometrica> PlantillasBiometricas => Set<PlantillaBiometrica>();
    public DbSet<EmpleadoFoto> EmpleadoFotos => Set<EmpleadoFoto>();
    public DbSet<EmpleadoAsignacion> EmpleadoAsignaciones => Set<EmpleadoAsignacion>();
    public DbSet<EmpleadoSector> EmpleadoSectores => Set<EmpleadoSector>();
    public DbSet<NovedadAdjunto> NovedadAdjuntos => Set<NovedadAdjunto>();
    public DbSet<Contrato> Contratos => Set<Contrato>();
    public DbSet<Sancion> Sanciones => Set<Sancion>();
    public DbSet<Asignacion> Asignaciones => Set<Asignacion>();
    public DbSet<SancionDocumento> SancionDocumentos => Set<SancionDocumento>();
    public DbSet<VacacionSaldo> VacacionSaldos => Set<VacacionSaldo>();
    public DbSet<VacacionPeriodo> VacacionPeriodos => Set<VacacionPeriodo>();
    public DbSet<VacacionImputacion> VacacionImputaciones => Set<VacacionImputacion>();
    public DbSet<VacacionRecibo> VacacionRecibos => Set<VacacionRecibo>();
    public DbSet<Feriado> Feriados => Set<Feriado>();
    public DbSet<FeriadoCompensado> FeriadosCompensados => Set<FeriadoCompensado>();
    public DbSet<Justificacion> Justificaciones => Set<Justificacion>();
    public DbSet<Novedad> Novedades => Set<Novedad>();
    public DbSet<NovedadCronosHistorial> NovedadesCronosHistorial => Set<NovedadCronosHistorial>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        // Usuarios y perfiles del panel en su propio esquema, separados de los datos de asistencia.
        b.Entity<Usuario>(e =>
        {
            e.ToTable("usuarios", "seguridad");
            e.Property(x => x.NombreCompleto).HasMaxLength(100);
            e.Property(x => x.Tamano).HasMaxLength(20);
            e.Property(x => x.Activo).HasDefaultValue(true).HasSentinel(true);
            e.Property(x => x.CreadoEn).HasDefaultValueSql("now()");
            e.HasMany(x => x.Secciones).WithMany().UsingEntity(
                "usuario_secciones",
                l => l.HasOne(typeof(Seccion)).WithMany().HasForeignKey("seccion_id").OnDelete(DeleteBehavior.Cascade),
                r => r.HasOne(typeof(Usuario)).WithMany().HasForeignKey("usuario_id").OnDelete(DeleteBehavior.Cascade),
                j => { j.ToTable("usuario_secciones", "seguridad"); j.HasKey("usuario_id", "seccion_id"); });
            e.HasMany(x => x.Asignaciones).WithMany().UsingEntity(
                "usuario_asignaciones",
                l => l.HasOne(typeof(Asignacion)).WithMany().HasForeignKey("asignacion_id").OnDelete(DeleteBehavior.Cascade),
                r => r.HasOne(typeof(Usuario)).WithMany().HasForeignKey("usuario_id").OnDelete(DeleteBehavior.Cascade),
                j => { j.ToTable("usuario_asignaciones", "seguridad"); j.HasKey("usuario_id", "asignacion_id"); });
        });
        b.Entity<UsuarioFoto>(e =>
        {
            e.ToTable("usuario_fotos", "seguridad");
            e.HasKey(x => x.UsuarioId);
            e.Property(x => x.Tipo).HasMaxLength(40);
            e.HasOne<Usuario>().WithOne().HasForeignKey<UsuarioFoto>(x => x.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<FeriadoCompensado>(e =>
        {
            e.ToTable("feriados_compensados");
            e.HasIndex(x => new { x.EmpleadoId, x.Fecha }).IsUnique();
            e.Property(x => x.Usuario).HasMaxLength(60);
            e.HasOne(x => x.Empleado).WithMany().HasForeignKey(x => x.EmpleadoId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<RegistroAuditoria>(e =>
        {
            e.ToTable("auditoria", "seguridad");
            e.Property(x => x.Fecha).HasDefaultValueSql("now()");
            e.Property(x => x.Usuario).HasMaxLength(60);
            e.Property(x => x.Ip).HasMaxLength(45);
            e.Property(x => x.Accion).HasMaxLength(20);
            e.Property(x => x.Tabla).HasMaxLength(60);
            e.Property(x => x.RegistroId).HasMaxLength(100);
            e.Property(x => x.Descripcion).HasMaxLength(300);
            e.Property(x => x.Cambios).HasColumnType("jsonb");
            e.HasIndex(x => x.Fecha);
            e.HasIndex(x => new { x.Tabla, x.RegistroId });
            e.HasIndex(x => new { x.Usuario, x.Fecha });
        });
        b.Entity<Microsoft.AspNetCore.Identity.IdentityRole>().ToTable("perfiles", "seguridad");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserRole<string>>().ToTable("usuario_perfiles", "seguridad");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserClaim<string>>().ToTable("usuario_claims", "seguridad");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserLogin<string>>().ToTable("usuario_logins", "seguridad");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityUserToken<string>>().ToTable("usuario_tokens", "seguridad");
        b.Entity<Microsoft.AspNetCore.Identity.IdentityRoleClaim<string>>().ToTable("perfil_claims", "seguridad");

        b.Entity<Reloj>(e =>
        {
            e.ToTable("relojes");
            e.HasOne(x => x.Asignacion).WithMany().OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Nombre).HasMaxLength(100);
            e.Property(x => x.Ip).HasMaxLength(45);
            e.Property(x => x.Serie).HasMaxLength(50);
            e.Property(x => x.Activo).HasDefaultValue(true).HasSentinel(true);
            e.Property(x => x.CreadoEn).HasDefaultValueSql("now()");
            e.HasIndex(x => new { x.Ip, x.NumeroEquipo }).IsUnique();
            e.HasIndex(x => x.CronosId).IsUnique();
            e.Property(x => x.Tipo).HasMaxLength(10).HasDefaultValue(TipoReloj.Hf19n).HasSentinel(TipoReloj.Hf19n);
            e.Property(x => x.SincronizaCronos).HasDefaultValue(true).HasSentinel(true);
            e.Property(x => x.IntervaloMinutos).HasDefaultValue(60).HasSentinel(60);
            e.Property(x => x.UltimaDescargaResultado).HasMaxLength(300);
            e.Property(x => x.UltimaDescargaEn).HasColumnType("timestamp without time zone"); // hora local del servidor
            e.Property(x => x.DesfaseLeidoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.PuestaEnHoraEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.PuestaEnHoraResultado).HasMaxLength(300);
            e.Property(x => x.PuestaEnHoraMotivo).HasMaxLength(20);
            e.Property(x => x.Modelo).HasMaxLength(30);
            e.Property(x => x.Firmware).HasMaxLength(30);
            e.Property(x => x.TipoFlag).HasMaxLength(12);
            e.Property(x => x.FirmwareLeidoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.UsuariosLeidosEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.UsuariosResultado).HasMaxLength(300);
            e.Property(x => x.BloqueosEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.BloqueosResultado).HasMaxLength(300);
            e.Property(x => x.RespaldoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.RespaldoResultado).HasMaxLength(300);
            e.Property(x => x.PinAdminEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.RespondeDesde).HasColumnType("timestamp without time zone");
            e.Property(x => x.PingEn).HasColumnType("timestamp without time zone");
        });

        b.Entity<Empleado>(e =>
        {
            e.ToTable("empleados");
            e.Property(x => x.Apellido).HasMaxLength(100);
            e.Property(x => x.Nombre).HasMaxLength(100);
            e.Property(x => x.Documento).HasMaxLength(20);
            e.Property(x => x.Legajo).HasMaxLength(20);
            e.Property(x => x.Cuil).HasMaxLength(20);
            e.Property(x => x.CalculaExtras).HasDefaultValue(true).HasSentinel(true);
            e.Property(x => x.Activo).HasDefaultValue(true).HasSentinel(true);
            e.Property(x => x.CreadoEn).HasDefaultValueSql("now()");
            e.Property(x => x.ActualizadoEn).HasDefaultValueSql("now()");
            e.HasIndex(x => x.NumeroReloj).IsUnique();
            e.Ignore(x => x.Ingreso);
            e.HasIndex(x => x.CronosIdPersona).IsUnique();
            e.HasOne(x => x.Seccion).WithMany().OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Asignacion).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.MotivoBaja).HasMaxLength(200);
            e.Property(x => x.EstadoCambiadoPor).HasMaxLength(100);
            e.Property(x => x.Sexo).HasMaxLength(1);
            e.Property(x => x.EstadoCivil).HasMaxLength(30);
            e.Property(x => x.Nacionalidad).HasMaxLength(40);
            e.Property(x => x.Domicilio).HasMaxLength(150);
            e.Property(x => x.Localidad).HasMaxLength(80);
            e.Property(x => x.Provincia).HasMaxLength(60);
            e.Property(x => x.CodigoPostal).HasMaxLength(10);
            e.Property(x => x.Telefono).HasMaxLength(40);
            e.Property(x => x.Mail).HasMaxLength(120);
            e.Property(x => x.ContactoEmergencia).HasMaxLength(100);
            e.Property(x => x.TelefonoEmergencia).HasMaxLength(40);
            e.Property(x => x.ObraSocial).HasMaxLength(80);
            e.Property(x => x.Puesto).HasMaxLength(80);
            e.Property(x => x.NotasLegajo).HasMaxLength(1000);
        });

        b.Entity<Seccion>(e =>
        {
            e.ToTable("secciones");
            e.Property(x => x.SincronizaCronos).HasDefaultValue(true).HasSentinel(true);
            e.Property(x => x.Codigo).HasMaxLength(20);
            e.Property(x => x.Descripcion).HasMaxLength(60);
            e.Property(x => x.OtrosNombres).HasMaxLength(500);
            e.HasOne(x => x.Asignacion).WithMany().OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Horario).WithMany().OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.CronosId).IsUnique();
        });

        b.Entity<Importacion>(e =>
        {
            e.ToTable("importaciones");
            e.Property(x => x.ArchivoNombre).HasMaxLength(260);
            e.Property(x => x.ArchivoSha256).HasMaxLength(64).IsFixedLength();
            e.Property(x => x.Estado).HasMaxLength(20);
            e.Property(x => x.IniciadaEn).HasDefaultValueSql("now()");
            e.HasIndex(x => x.ArchivoSha256);
            e.HasOne(x => x.Reloj).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<FichadaOriginal>(e =>
        {
            e.ToTable("fichadas_originales");
            e.Property(x => x.FechaHora).HasColumnType("timestamp without time zone");
            e.Property(x => x.RegistradaEn).HasDefaultValueSql("now()");
            e.HasIndex(x => new { x.RelojId, x.UsuarioIdRaw, x.FechaHora, x.ModoVerificacionRaw })
                .IsUnique().HasDatabaseName("ux_fichadas_originales_clave");
            e.HasIndex(x => new { x.UsuarioIdRaw, x.FechaHora });
            e.HasIndex(x => x.FechaHora);
            e.HasOne(x => x.Reloj).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Importacion).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<FichadaRechazada>(e =>
        {
            e.ToTable("fichadas_rechazadas");
            e.HasIndex(x => new { x.ImportacionId, x.NumeroLinea }).IsUnique();
            e.HasOne(x => x.Importacion).WithMany().OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<FichadaCronos>(e =>
        {
            e.ToTable("fichadas_cronos");
            e.HasKey(x => x.CronosId);
            e.Property(x => x.CronosId).ValueGeneratedNever();
            e.Property(x => x.FechaHora).HasColumnType("timestamp without time zone");
            e.Property(x => x.ImportadaEn).HasDefaultValueSql("now()");
            e.Property(x => x.ActualizadaEn).HasDefaultValueSql("now()");
            e.HasIndex(x => new { x.NumeroReloj, x.FechaHora });
            e.HasIndex(x => new { x.RelojId, x.FechaHora });
            e.HasOne(x => x.Reloj).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<FichadaUnificada>(e =>
        {
            e.Property(x => x.FechaHora).HasColumnType("timestamp without time zone");
            e.ToView("v_fichadas_unificadas");
            e.HasNoKey();
        });

        b.Entity<FichadaAjuste>(e =>
        {
            e.ToTable("fichadas_ajustes", t =>
            {
                t.HasCheckConstraint("ck_fichadas_ajustes_tipo",
                    "(tipo = 'ALTA' AND fecha_hora IS NOT NULL AND origen IS NULL AND origen_id IS NULL) OR " +
                    "(tipo = 'BAJA' AND fecha_hora IS NULL AND origen IN ('RELOJ','CRONOS','AJUSTE') AND origen_id IS NOT NULL)");
                t.HasCheckConstraint("ck_fichadas_ajustes_motivo", "length(trim(motivo)) > 0");
            });
            e.Property(x => x.Tipo).HasMaxLength(4);
            e.Property(x => x.FechaHora).HasColumnType("timestamp without time zone");
            e.Property(x => x.Origen).HasMaxLength(10);
            e.Property(x => x.Motivo).HasMaxLength(200);
            e.Property(x => x.Usuario).HasMaxLength(60);
            e.Property(x => x.AnuladoPor).HasMaxLength(60);
            e.Property(x => x.AnuladoMotivo).HasMaxLength(200);
            e.Property(x => x.CreadoEn).HasDefaultValueSql("now()");
            e.HasIndex(x => new { x.EmpleadoId, x.FechaHora });
            e.HasIndex(x => new { x.Origen, x.OrigenId });
            e.HasOne(x => x.Empleado).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<NovedadHoraria>(e =>
        {
            e.ToTable("novedades_horarias", t => t.HasCheckConstraint("ck_novedades_horarias_rango", "hasta > desde"));
            e.Property(x => x.Desde).HasColumnType("timestamp without time zone");
            e.Property(x => x.Hasta).HasColumnType("timestamp without time zone");
            e.Property(x => x.Observacion).HasMaxLength(200);
            e.Property(x => x.Usuario).HasMaxLength(60);
            e.Property(x => x.AnuladaPor).HasMaxLength(60);
            e.Property(x => x.CreadoEn).HasDefaultValueSql("now()");
            e.HasIndex(x => new { x.EmpleadoId, x.Desde });
            e.HasOne(x => x.Empleado).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Justificacion).WithMany().OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<FichadaEfectiva>(e =>
        {
            e.Property(x => x.FechaHora).HasColumnType("timestamp without time zone");
            e.ToView("v_fichadas_efectivas");
            e.HasNoKey();
        });

        b.Entity<Parametro>(e =>
        {
            e.ToTable("parametros");
            e.HasKey(x => x.Clave);
            e.Property(x => x.Clave).HasMaxLength(60);
            e.Property(x => x.ActualizadoPor).HasMaxLength(60);
            e.Property(x => x.ActualizadoEn).HasDefaultValueSql("now()");
        });

        b.Entity<InformeProgramado>(e =>
        {
            e.ToTable("informes_programados");
            e.Property(x => x.Informe).HasMaxLength(40);
            e.Property(x => x.Frecuencia).HasMaxLength(10);
            e.Property(x => x.Destinatarios).HasMaxLength(500);
            e.Property(x => x.CreadoPor).HasMaxLength(60);
            e.Property(x => x.UltimoResultado).HasMaxLength(300);
            e.Property(x => x.UltimoEnvioEn).HasColumnType("timestamp without time zone"); // hora local del servidor
            e.Property(x => x.CreadoEn).HasDefaultValueSql("now()");
            e.Property(x => x.Activo).HasDefaultValue(true).HasSentinel(true);
            e.HasOne(x => x.Seccion).WithMany().OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<CorreoEnviado>(e =>
        {
            e.ToTable("correos_enviados");
            e.Property(x => x.Asunto).HasMaxLength(300);
            e.Property(x => x.Destinatarios).HasMaxLength(500);
            e.Property(x => x.Origen).HasMaxLength(12);
            e.Property(x => x.Resultado).HasMaxLength(300);
            e.Property(x => x.Usuario).HasMaxLength(60);
            e.Property(x => x.EnviadoEn).HasDefaultValueSql("now()");
            e.HasIndex(x => x.EnviadoEn);
            e.HasOne(x => x.InformeProgramado).WithMany().OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Concepto>(e =>
        {
            e.ToTable("conceptos");
            e.Property(x => x.Codigo).HasMaxLength(10);
            e.Property(x => x.Etiqueta).HasMaxLength(40);
            e.Property(x => x.Tipo).HasMaxLength(1);
            e.HasIndex(x => x.Codigo).IsUnique();
            e.HasIndex(x => x.CronosId).IsUnique();
        });

        b.Entity<Horario>(e =>
        {
            e.ToTable("horarios");
            e.Property(x => x.Codigo).HasMaxLength(20);
            e.Property(x => x.Descripcion).HasMaxLength(60);
            e.Property(x => x.Observaciones).HasMaxLength(500);
            e.Property(x => x.ModoSabado).HasMaxLength(1);
            e.HasOne(x => x.Asignacion).WithMany().OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Tipo).HasMaxLength(10);
            e.Property(x => x.Calculo).HasMaxLength(1);
            e.Property(x => x.PausaDescuento).HasMaxLength(1).HasDefaultValue(DescuentoPausa.No);
            e.Property(x => x.Nocturnas).HasMaxLength(1).HasDefaultValue(ModoNocturnas.General);
            e.Property(x => x.Activo).HasDefaultValue(true).HasSentinel(true);
            e.Property(x => x.SincronizaCronos).HasDefaultValue(true).HasSentinel(true);
            e.HasIndex(x => x.CronosId).IsUnique();
            e.HasMany(x => x.Jornadas).WithOne().HasForeignKey(x => x.HorarioId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Jornada>(e =>
        {
            e.ToTable("jornadas");
            e.Property(x => x.DiasSemana).HasMaxLength(7).IsFixedLength();
            e.Property(x => x.CronosTabla).HasMaxLength(20);
            e.Property(x => x.Concepto1Id).HasColumnName("concepto1_id");
            e.Property(x => x.Concepto2Id).HasColumnName("concepto2_id");
            e.Property(x => x.Concepto3Id).HasColumnName("concepto3_id");
            e.HasIndex(x => new { x.HorarioId, x.Orden });
            e.HasIndex(x => new { x.CronosTabla, x.CronosId }).IsUnique();
            foreach (var fk in new[] { "ConceptoAntesId", "ConceptoDentroId", "ConceptoDespuesId", "Concepto1Id", "Concepto2Id", "Concepto3Id" })
                e.HasOne<Concepto>().WithMany().HasForeignKey(fk).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Contrato>(e =>
        {
            e.ToTable("contratos");
            e.HasIndex(x => x.EmpleadoId);
            e.HasOne(x => x.Empleado).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Modalidad).HasMaxLength(20);
            e.Property(x => x.Decision).HasMaxLength(20);
            e.Property(x => x.MotivoEventual).HasMaxLength(200);
            e.Property(x => x.Notas).HasMaxLength(1000);
            e.Property(x => x.DecisionPor).HasMaxLength(100);
            e.Property(x => x.ConsultadoPor).HasMaxLength(100);
            e.Property(x => x.EvaluadoPor).HasMaxLength(100);
            e.Property(x => x.CreadoPor).HasMaxLength(100);
            e.Property(x => x.ModificadoPor).HasMaxLength(100);
        });
        b.Entity<Asignacion>(e =>
        {
            e.ToTable("asignaciones");
            e.Property(x => x.Nombre).HasMaxLength(60);
            e.HasIndex(x => x.Nombre).IsUnique();
            e.Property(x => x.Activa).HasDefaultValue(true).HasSentinel(true);
            e.HasData(new Asignacion { Id = 1, Nombre = "Central" }, new Asignacion { Id = 2, Nombre = "Locales", InicioPeriodo = 1 }); // los locales liquidan por mes calendario
        });
        b.Entity<Sancion>(e =>
        {
            e.ToTable("sanciones");
            e.HasIndex(x => x.EmpleadoId);
            e.HasOne(x => x.Empleado).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Novedad).WithMany().OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Documento).WithOne().HasForeignKey<SancionDocumento>(d => d.SancionId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Tipo).HasMaxLength(20);
            e.Property(x => x.Motivo).HasMaxLength(200);
            e.Property(x => x.Texto).HasMaxLength(20000);
            e.Property(x => x.CargadoPor).HasMaxLength(100);
            e.Property(x => x.ModificadoPor).HasMaxLength(100);
            e.Property(x => x.AnuladaPor).HasMaxLength(100);
            e.Property(x => x.AnuladaMotivo).HasMaxLength(200);
        });
        b.Entity<SancionDocumento>(e =>
        {
            e.ToTable("sancion_documentos");
            e.HasIndex(x => x.SancionId).IsUnique();
            e.Property(x => x.Nombre).HasMaxLength(200);
            e.Property(x => x.TipoContenido).HasMaxLength(100);
            e.Property(x => x.SubidoPor).HasMaxLength(100);
        });
        b.Entity<VacacionSaldo>(e =>
        {
            e.ToTable("vacacion_saldos");
            e.HasIndex(x => new { x.EmpleadoId, x.Anio }).IsUnique();
            e.HasOne(x => x.Empleado).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.TipoCalculo).HasMaxLength(10);
            e.Property(x => x.AjustadoPor).HasMaxLength(100);
            e.Ignore(x => x.Base);
        });
        b.Entity<VacacionPeriodo>(e =>
        {
            e.ToTable("vacacion_periodos");
            e.HasIndex(x => x.EmpleadoId);
            e.HasIndex(x => x.NumeroRecibo).IsUnique();
            e.HasIndex(x => x.OrigenBragatexId).IsUnique();
            e.HasOne(x => x.Empleado).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Novedad).WithMany().OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Tipo).HasMaxLength(12);
            e.Property(x => x.Observacion).HasMaxLength(500);
            e.Property(x => x.NumeroRecibo).HasMaxLength(30);
            e.Property(x => x.CargadoPor).HasMaxLength(100);
            e.Property(x => x.ModificadoPor).HasMaxLength(100);
            e.Property(x => x.AnuladoPor).HasMaxLength(100);
        });
        b.Entity<VacacionImputacion>(e =>
        {
            e.ToTable("vacacion_imputaciones");
            e.HasOne(x => x.Periodo).WithMany(p => p.Imputaciones).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<VacacionRecibo>(e =>
        {
            e.ToTable("vacacion_recibos");
            e.HasKey(x => x.PeriodoId);
            e.HasOne(x => x.Periodo).WithOne().HasForeignKey<VacacionRecibo>(x => x.PeriodoId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Nombre).HasMaxLength(200);
            e.Property(x => x.TipoContenido).HasMaxLength(100);
            e.Property(x => x.SubidoPor).HasMaxLength(100);
        });
        b.Entity<NovedadAdjunto>(e =>
        {
            e.ToTable("novedad_adjuntos");
            e.HasOne(x => x.Novedad).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.NovedadId);
            e.Property(x => x.Nombre).HasMaxLength(200);
            e.Property(x => x.TipoContenido).HasMaxLength(100);
            e.Property(x => x.SubidoPor).HasMaxLength(100);
        });
        b.Entity<EmpleadoAsignacion>(e =>
        {
            e.ToTable("empleado_asignaciones");
            e.HasIndex(x => new { x.EmpleadoId, x.Desde }).IsUnique();
            e.HasOne(x => x.Empleado).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Asignacion).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Usuario).HasMaxLength(100);
            e.Property(x => x.Observacion).HasMaxLength(200);
        });
        b.Entity<EmpleadoSector>(e =>
        {
            e.ToTable("empleado_sectores");
            e.HasIndex(x => new { x.EmpleadoId, x.Desde }).IsUnique();
            e.HasOne(x => x.Empleado).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Seccion).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Usuario).HasMaxLength(100);
            e.Property(x => x.Observacion).HasMaxLength(200);
        });
        b.Entity<EmpleadoFoto>(e =>
        {
            e.ToTable("empleado_fotos");
            e.HasKey(x => x.EmpleadoId);
            e.HasOne<Empleado>().WithOne().HasForeignKey<EmpleadoFoto>(x => x.EmpleadoId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Tipo).HasMaxLength(40);
        });
        b.Entity<PlantillaBiometrica>(e =>
        {
            e.ToTable("plantillas_biometricas");
            e.HasIndex(x => new { x.EmpleadoId, x.Tipo, x.Indice }).IsUnique();
            e.HasOne(x => x.Empleado).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Tipo).HasMaxLength(10);
            e.Property(x => x.Origen).HasMaxLength(100);
            e.Property(x => x.HashOrigen).HasMaxLength(32);
        });
        b.Entity<RelojEnrolado>(e =>
        {
            e.ToTable("reloj_enrolados");
            e.HasIndex(x => new { x.RelojId, x.NumeroReloj }).IsUnique();
            e.HasOne(x => x.Reloj).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Respaldos).HasMaxLength(200);
            e.Property(x => x.LeidoEn).HasColumnType("timestamp without time zone");
        });
        b.Entity<Respaldo>(e =>
        {
            e.ToTable("respaldos");
            e.HasIndex(x => x.Fecha);
            e.Property(x => x.Fecha).HasColumnType("timestamp without time zone");
            e.Property(x => x.Archivo).HasMaxLength(200);
            e.Property(x => x.Mensaje).HasMaxLength(500);
        });
        b.Entity<Latido>(e =>
        {
            e.ToTable("latidos");
            e.HasKey(x => x.Servicio);
            e.Property(x => x.Servicio).HasMaxLength(50);
            e.Property(x => x.UltimoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.IniciadoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.EquipoIniciadoEn).HasColumnType("timestamp without time zone");
        });
        b.Entity<CorteServidor>(e =>
        {
            e.ToTable("cortes_servidor");
            e.HasIndex(x => x.Desde);
            e.Ignore(x => x.Minutos);
            e.Property(x => x.Desde).HasColumnType("timestamp without time zone");
            e.Property(x => x.Hasta).HasColumnType("timestamp without time zone");
            e.Property(x => x.Tipo).HasMaxLength(20);
            e.Property(x => x.Origen).HasMaxLength(20);
            e.Property(x => x.Motivo).HasMaxLength(300);
        });
        b.Entity<RelojCopia>(e =>
        {
            e.ToTable("reloj_copias");
            e.HasIndex(x => new { x.RelojId, x.HechaEn });
            e.HasIndex(x => x.EmpleadoId);
            e.HasOne(x => x.Reloj).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Empleado).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Motivo).HasMaxLength(20);
            e.Property(x => x.PedidoPor).HasMaxLength(100);
            e.Property(x => x.Resultado).HasMaxLength(300);
            e.Property(x => x.PedidoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.IntentoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.HechaEn).HasColumnType("timestamp without time zone");
        });
        b.Entity<RelojAjuste>(e =>
        {
            e.ToTable("reloj_ajustes");
            e.HasIndex(x => new { x.RelojId, x.En });
            e.HasOne(x => x.Reloj).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.En).HasColumnType("timestamp without time zone");
            e.Property(x => x.Motivo).HasMaxLength(20);
            e.Property(x => x.Resultado).HasMaxLength(300);
        });
        b.Entity<RelojCaida>(e =>
        {
            e.ToTable("reloj_caidas");
            e.HasIndex(x => new { x.RelojId, x.Desde });
            e.HasOne(x => x.Reloj).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Desde).HasColumnType("timestamp without time zone");
            e.Property(x => x.Hasta).HasColumnType("timestamp without time zone");
        });

        b.Entity<RelojAcceso>(e =>
        {
            e.ToTable("reloj_accesos");
            e.HasIndex(x => new { x.RelojId, x.PedidoEn });
            e.HasIndex(x => x.Estado);
            e.HasOne(x => x.Reloj).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Estado).HasMaxLength(20);
            e.Property(x => x.Motivo).HasMaxLength(200);
            e.Property(x => x.PedidoPor).HasMaxLength(100);
            e.Property(x => x.CerradoPor).HasMaxLength(100);
            e.Property(x => x.Resultado).HasMaxLength(300);
            e.Property(x => x.PedidoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.AbiertoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.VenceEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.CierrePedidoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.CerradoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.IntentoEn).HasColumnType("timestamp without time zone");
        });
        b.Entity<RelojTarjeta>(e =>
        {
            e.ToTable("reloj_tarjetas");
            e.HasIndex(x => new { x.RelojId, x.GrabadaEn });
            e.HasIndex(x => x.EmpleadoId);
            e.HasOne(x => x.Reloj).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Empleado).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.PedidoPor).HasMaxLength(100);
            e.Property(x => x.Resultado).HasMaxLength(300);
            e.Property(x => x.PedidoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.IntentoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.GrabadaEn).HasColumnType("timestamp without time zone");
        });
        b.Entity<EmpleadoReduccion>(e =>
        {
            e.ToTable("empleado_reducciones");
            e.HasIndex(x => x.EmpleadoId);
            e.HasOne(x => x.Empleado).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Motivo).HasMaxLength(30);
            e.Property(x => x.Observacion).HasMaxLength(300);
            e.Property(x => x.CreadoPor).HasMaxLength(100);
            e.Property(x => x.AnuladaPor).HasMaxLength(100);
            e.Property(x => x.CreadoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.AnuladaEn).HasColumnType("timestamp without time zone");
        });
        b.Entity<EmpleadoBloqueo>(e =>
        {
            e.ToTable("empleado_bloqueos");
            e.HasIndex(x => x.EmpleadoId);
            e.HasOne(x => x.Empleado).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Motivo).HasMaxLength(200);
            e.Property(x => x.CreadoPor).HasMaxLength(100);
            e.Property(x => x.LevantadoPor).HasMaxLength(100);
            e.Property(x => x.CreadoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.LevantadoEn).HasColumnType("timestamp without time zone");
        });
        b.Entity<RelojBloqueo>(e =>
        {
            e.ToTable("reloj_bloqueos");
            e.HasIndex(x => new { x.RelojId, x.NumeroReloj }).IsUnique();
            e.HasOne(x => x.Reloj).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Resultado).HasMaxLength(20);
            e.Property(x => x.BloqueadoEn).HasColumnType("timestamp without time zone");
        });
        b.Entity<EmpleadoReloj>(e =>
        {
            e.ToTable("empleado_relojes");
            e.HasIndex(x => new { x.EmpleadoId, x.RelojId }).IsUnique();
            e.HasOne(x => x.Empleado).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Reloj).WithMany().OnDelete(DeleteBehavior.Cascade);
            // Hora local, como las fichadas (se compara con FichadaEfectiva.FechaHora).
            e.Property(x => x.PedidoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.EnroladoEn).HasColumnType("timestamp without time zone");
            e.Property(x => x.PedidoPor).HasMaxLength(100);
            e.Property(x => x.MarcadoPor).HasMaxLength(100);
        });
        b.Entity<EmpleadoHorario>(e =>
        {
            e.ToTable("empleado_horarios");
            e.HasIndex(x => new { x.EmpleadoId, x.VigenteDesde }).IsUnique();
            e.HasOne(x => x.Empleado).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Horario).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Usuario).HasMaxLength(100);
            e.Property(x => x.Observacion).HasMaxLength(200);
        });

        b.Entity<Feriado>(e =>
        {
            e.ToTable("feriados");
            e.Property(x => x.Descripcion).HasMaxLength(60);
            e.HasIndex(x => x.Fecha).IsUnique();
            e.HasIndex(x => x.CronosId).IsUnique();
            e.Property(x => x.SincronizaCronos).HasDefaultValue(true).HasSentinel(true);
            e.Property(x => x.Activo).HasDefaultValue(true).HasSentinel(true);
            e.Property(x => x.Secciones).HasDefaultValueSql("'{}'::integer[]");
            e.Property(x => x.ModificadoPor).HasMaxLength(100);
        });

        b.Entity<Justificacion>(e =>
        {
            e.ToTable("justificaciones");
            e.Property(x => x.Codigo).HasMaxLength(10);
            e.Property(x => x.Descripcion).HasMaxLength(60);
            e.Property(x => x.ExportacionHoras).HasMaxLength(10);
            e.Property(x => x.ExportacionVeces).HasMaxLength(10);
            e.HasIndex(x => x.Codigo).IsUnique();
            e.HasIndex(x => x.CronosId).IsUnique();
        });

        b.Entity<Novedad>(e =>
        {
            e.ToTable("novedades");
            e.Property(x => x.Tipo).HasMaxLength(1);
            e.Property(x => x.Descripcion).HasMaxLength(60);
            e.Property(x => x.DiasSemana).HasMaxLength(7).IsFixedLength();
            e.Property(x => x.Observacion).HasMaxLength(200);
            e.Property(x => x.Usuario).HasMaxLength(60);
            e.Property(x => x.AnuladaPor).HasMaxLength(60);
            e.HasIndex(x => x.CronosId).IsUnique();
            e.Property(x => x.SincronizaCronos).HasDefaultValue(true).HasSentinel(true);
            e.HasIndex(x => new { x.Desde, x.Hasta });
            e.HasOne(x => x.Horario).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Justificacion).WithMany().OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Empleados).WithMany().UsingEntity(
                "novedad_empleados",
                l => l.HasOne(typeof(Empleado)).WithMany().HasForeignKey("empleado_id").OnDelete(DeleteBehavior.Cascade),
                r => r.HasOne(typeof(Novedad)).WithMany().HasForeignKey("novedad_id").OnDelete(DeleteBehavior.Cascade),
                j => j.HasKey("novedad_id", "empleado_id"));
        });

        b.Entity<NovedadCronosHistorial>(e =>
        {
            e.ToTable("novedades_cronos_historial");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Fecha).HasColumnType("timestamp without time zone");
            e.Property(x => x.Accion).HasMaxLength(20);
            e.Property(x => x.Usuario).HasMaxLength(80);
            e.HasIndex(x => x.CronosNovedadId);
        });

        b.Entity<FichadaEmpleado>(e =>
        {
            e.Property(x => x.FechaHora).HasColumnType("timestamp without time zone");
            e.ToView("v_fichadas");
            e.HasNoKey();
        });
    }
}

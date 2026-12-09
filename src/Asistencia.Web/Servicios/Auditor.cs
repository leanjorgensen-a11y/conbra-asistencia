using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Asistencia.Web.Servicios;

/// <summary>Quien esta usando el panel y desde donde, para la auditoria.</summary>
public sealed class Operador(IHttpContextAccessor http)
{
    /// <summary>"(sistema)" fuera de una pagina (tareas programadas, --crear-admin).</summary>
    public string Usuario => Recortar(http.HttpContext == null ? "(sistema)" : http.HttpContext.User.Identity?.Name ?? "(sin sesión)", 60)!;

    public string? Ip
    {
        get
        {
            var ip = http.HttpContext?.Connection.RemoteIpAddress;
            if (ip == null) return null;
            return (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString();
        }
    }

    internal static string? Recortar(string? texto, int largo) => texto == null || texto.Length <= largo ? texto : texto[..(largo - 1)] + "…";
}

/// <summary>Eventos que no son cambios de datos: ingresos, salidas, claves, asignaciones masivas, purgas.</summary>
public sealed class Auditor(AsistenciaContext db, Operador operador)
{
    public async Task RegistrarAsync(string accion, string? descripcion, string? tabla = null, string? registroId = null, string? usuario = null, object? cambios = null)
    {
        db.Auditoria.Add(new RegistroAuditoria
        {
            Fecha = DateTime.UtcNow,
            Usuario = Operador.Recortar(usuario, 60) ?? operador.Usuario,
            Ip = operador.Ip,
            Accion = accion,
            Tabla = tabla,
            RegistroId = Operador.Recortar(registroId, 100),
            Descripcion = Operador.Recortar(descripcion, 300),
            Cambios = cambios == null ? null : JsonSerializer.Serialize(cambios, AuditoriaInterceptor.Json),
        });
        await db.SaveChangesAsync();
    }
}

/// <summary>
/// Registra solo cada alta, modificacion y baja que se guarda desde el panel, con los valores de antes y despues.
/// Lo que hace el Conector (sincronizacion con Cronos, importaciones) no pasa por aca: seria demasiado volumen.
/// Los ExecuteUpdate / ExecuteDelete tampoco pasan: esos se registran a mano con <see cref="Auditor"/>.
/// </summary>
public sealed class AuditoriaInterceptor(Operador operador) : SaveChangesInterceptor
{
    /// <summary>Campos que no se guardan nunca (secretos) o que cambian solos y solo meten ruido.</summary>
    private static readonly HashSet<string> CamposIgnorados =
    [
        nameof(Usuario.PasswordHash), nameof(Usuario.SecurityStamp), nameof(Usuario.ConcurrencyStamp),
        nameof(Usuario.NormalizedUserName), nameof(Usuario.NormalizedEmail), nameof(Usuario.AccessFailedCount),
        nameof(Usuario.UltimoIngreso), "NormalizedName", nameof(RelojAcceso.PinCifrado), nameof(Reloj.PinAdminCifrado),
    ];

    private static readonly HashSet<Type> TiposIgnorados = [typeof(RegistroAuditoria), typeof(IdentityUserToken<string>)];

    internal static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    private sealed class Pendiente
    {
        public required EntityEntry Entrada { get; init; }
        public required string Accion { get; init; }
        public required string Tabla { get; init; }
        public string? Clave { get; set; }
        public required Dictionary<string, object?> Cambios { get; init; }
        public string? Descripcion { get; set; }
        public int? EmpleadoId { get; init; }
    }

    private List<Pendiente>? pendientes;
    private bool guardando;

    public override InterceptionResult<int> SavingChanges(DbContextEventData e, InterceptionResult<int> result)
    {
        Preparar(e.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData e, InterceptionResult<int> result, CancellationToken ct = default)
    {
        Preparar(e.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData e, int result)
    {
        var registros = Armar(e.Context);
        if (registros.Count > 0) Guardar(e.Context!, registros, ctx => { ctx.SaveChanges(); return Task.CompletedTask; }).GetAwaiter().GetResult();
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData e, int result, CancellationToken ct = default)
    {
        var registros = Armar(e.Context);
        if (registros.Count > 0) await Guardar(e.Context!, registros, ctx => ctx.SaveChangesAsync(ct));
        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData e) => pendientes = null;

    public override Task SaveChangesFailedAsync(DbContextErrorEventData e, CancellationToken ct = default)
    {
        pendientes = null;
        return Task.CompletedTask;
    }

    private void Preparar(DbContext? ctx)
    {
        if (ctx == null || guardando) return;
        ctx.ChangeTracker.DetectChanges();
        pendientes = [];
        foreach (var en in ctx.ChangeTracker.Entries())
        {
            if (en.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            if (TiposIgnorados.Contains(en.Metadata.ClrType)) continue;

            var cambios = new Dictionary<string, object?>();
            foreach (var p in en.Properties)
            {
                var nombre = p.Metadata.Name;
                // La clave propia no aporta (va en RegistroId), salvo en las tablas de relacion, donde la clave son las dos puntas.
                if (CamposIgnorados.Contains(nombre) || p.Metadata.IsPrimaryKey() && !p.Metadata.IsForeignKey() && en.State != EntityState.Deleted) continue;
                switch (en.State)
                {
                    case EntityState.Added when p.CurrentValue != null:
                        cambios[nombre] = Valor(p.CurrentValue);
                        break;
                    case EntityState.Deleted when p.OriginalValue != null:
                        cambios[nombre] = Valor(p.OriginalValue);
                        break;
                    case EntityState.Modified when p.IsModified && !Iguales(p.OriginalValue, p.CurrentValue):
                        cambios[nombre] = new Dictionary<string, object?> { ["antes"] = Valor(p.OriginalValue), ["despues"] = Valor(p.CurrentValue) };
                        break;
                }
            }
            if (en.State == EntityState.Modified && cambios.Count == 0) continue;

            var pendiente = new Pendiente
            {
                Entrada = en,
                Accion = en.State switch { EntityState.Added => AccionesAuditoria.Alta, EntityState.Deleted => AccionesAuditoria.Baja, _ => AccionesAuditoria.Modificacion },
                Tabla = en.Metadata.GetTableName() ?? en.Metadata.ShortName(),
                Cambios = cambios,
                Descripcion = Descripcion(en, ctx),
                EmpleadoId = en.Metadata.FindProperty("EmpleadoId") is { } pe ? en.Property(pe.Name).CurrentValue as int? : null,
            };
            // Las claves que genera la base (altas) recien se conocen despues de guardar.
            if (!(en.State == EntityState.Added && en.Properties.Any(p => p.Metadata.IsPrimaryKey() && p.IsTemporary)))
                pendiente.Clave = Clave(en);
            pendientes.Add(pendiente);
        }
    }

    private List<RegistroAuditoria> Armar(DbContext? ctx)
    {
        var lista = pendientes;
        pendientes = null;
        if (ctx == null || guardando || lista is not { Count: > 0 }) return [];

        // Para lo que cuelga de un empleado (novedades, ajustes, contratos...) se muestra a quien corresponde.
        var ids = lista.Where(p => p.EmpleadoId != null).Select(p => p.EmpleadoId!.Value).Distinct().ToList();
        var nombres = ids.Count == 0 || ctx is not AsistenciaContext db ? [] :
            db.Empleados.AsNoTracking().Where(x => ids.Contains(x.Id))
                .Select(x => new { x.Id, x.Apellido, x.Nombre, x.Legajo })
                .AsEnumerable()
                .ToDictionary(x => x.Id, x => $"{x.Apellido}, {x.Nombre}" + (x.Legajo != null ? $" (legajo {x.Legajo})" : ""));

        var ahora = DateTime.UtcNow;
        return lista.Select(p => new RegistroAuditoria
        {
            Fecha = ahora,
            Usuario = operador.Usuario,
            Ip = operador.Ip,
            Accion = p.Accion,
            Tabla = p.Tabla,
            RegistroId = Operador.Recortar(p.Clave ?? Clave(p.Entrada), 100),
            Descripcion = Operador.Recortar(
                p.EmpleadoId is int id && nombres.TryGetValue(id, out var n) ? (p.Descripcion == null ? n : $"{n} · {p.Descripcion}") : p.Descripcion, 300),
            Cambios = p.Cambios.Count == 0 ? null : JsonSerializer.Serialize(p.Cambios, Json),
        }).ToList();
    }

    private async Task Guardar(DbContext ctx, List<RegistroAuditoria> registros, Func<DbContext, Task> guardar)
    {
        guardando = true;
        try
        {
            ctx.AddRange(registros);
            await guardar(ctx);
        }
        finally
        {
            guardando = false;
        }
    }

    private static string Clave(EntityEntry en) =>
        string.Join(" / ", en.Metadata.FindPrimaryKey()?.Properties.Select(k => en.Property(k.Name).CurrentValue?.ToString()) ?? []);

    /// <summary>Un texto para reconocer el registro sin abrirlo.</summary>
    private static string? Descripcion(EntityEntry en, DbContext ctx)
    {
        if (en.Entity is IdentityUserRole<string> ur)
        {
            var perfil = ctx.Set<IdentityRole>().Find(ur.RoleId)?.Name;
            var usuario = ctx.Set<Usuario>().Find(ur.UserId)?.UserName;
            return $"Perfil {perfil} {(en.State == EntityState.Deleted ? "quitado a" : "para")} {usuario}";
        }
        string? V(string campo) => en.Metadata.FindProperty(campo) is { } p
            ? (en.State == EntityState.Deleted ? en.Property(p.Name).OriginalValue : en.Property(p.Name).CurrentValue)?.ToString()
            : null;
        if (en.Entity is Empleado) return $"{V("Apellido")}, {V("Nombre")}" + (V("Legajo") is { } l ? $" (legajo {l})" : "");
        if (en.Entity is Usuario) return $"{V("UserName")} ({V("NombreCompleto")})";
        foreach (var campo in new[] { "NombreCompleto", "Descripcion", "Nombre", "Titulo", "Clave" })
            if (V(campo) is { Length: > 0 } texto) return texto;
        return null;
    }

    /// <summary>Los archivos y los textos muy largos (logos, comprobantes) no se copian: se anota el tamaño.</summary>
    private static object? Valor(object? v) => v switch
    {
        byte[] b => $"(archivo de {Math.Max(1, b.Length / 1024)} KB)",
        string s when s.Length > 500 => $"(texto de {s.Length} caracteres)",
        _ => v,
    };

    private static bool Iguales(object? a, object? b) =>
        a is byte[] x && b is byte[] y ? x.AsSpan().SequenceEqual(y) : Equals(a, b);
}

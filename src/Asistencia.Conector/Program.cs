using Asistencia.Conector;
using Asistencia.Datos;
using Asistencia.Datos.Carga;
using Microsoft.EntityFrameworkCore;

// appsettings.json se busca junto al ejecutable, aunque se lo invoque desde otra carpeta.
var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});
builder.Services.AddWindowsService(o => o.ServiceName = "Asistencia.Conector");
// Las consultas a la base no van al Visor de eventos aunque un appsettings.json viejo lo pida (llenaban el registro).
if (OperatingSystem.IsWindows())
    builder.Logging.AddFilter<Microsoft.Extensions.Logging.EventLog.EventLogLoggerProvider>("Microsoft.EntityFrameworkCore", LogLevel.Warning);
builder.Services.Configure<OpcionesConector>(builder.Configuration.GetSection("Conector"));
builder.Services.AddDbContext<AsistenciaContext>(o => o
    .UseNpgsql(builder.Configuration.GetConnectionString("Asistencia"))
    .UseSnakeCaseNamingConvention());
builder.Services.AddScoped<ImportadorFichadas>();
Proteccion.Registrar(builder.Services, builder.Configuration);
builder.Services.AddScoped<ImportadorCronos>();
builder.Services.AddScoped<ImportadorFichadasCronos>();
builder.Services.AddScoped<ImportadorPlantillasCronos>();
builder.Services.AddScoped<ImportadorVacaciones>();
builder.Services.AddScoped<ImportadorLegajos>();

// Comandos de mantenimiento, sin iniciar el servicio:
//   Asistencia.Conector.exe --migrar               crea/actualiza las tablas de la base asistencia
//   Asistencia.Conector.exe --importar <csv>       importa un CSV puntual (no lo mueve)
//   Asistencia.Conector.exe --sincronizar-cronos   trae relojes, padron, horarios, feriados y novedades de Cronos
//   Asistencia.Conector.exe --fichadas-cronos [--completo]
//                                                  trae el historial de fichadas de Cronos (incremental o completo)
//   Asistencia.Conector.exe --plantillas-cronos     copia a Asis las caras, huellas y tarjetas que tiene Cronos (solo las nuevas o cambiadas)
//   Asistencia.Conector.exe --importar-vacaciones <json> [carpeta-recibos] [--aplicar]
//                                                  importa el modulo de vacaciones de Bragatex (sin --aplicar, solo simula)
//   Asistencia.Conector.exe --importar-legajos <json> [--aplicar]
//                                                  completa datos de legajo desde la planilla de RRHH (sin --aplicar, solo simula)
if (args.Length > 0 && args[0].StartsWith("--"))
{
    using var app = builder.Build();
    await using var scope = app.Services.CreateAsyncScope();
    switch (args[0])
    {
        case "--migrar":
            await scope.ServiceProvider.GetRequiredService<AsistenciaContext>().Database.MigrateAsync();
            Console.WriteLine("Base actualizada.");
            return 0;
        case "--importar" when args.Length == 2:
            var r = await scope.ServiceProvider.GetRequiredService<ImportadorFichadas>().ImportarAsync(args[1]);
            Console.WriteLine(r.YaImportado
                ? $"El archivo ya habia sido importado (importacion {r.ImportacionId})."
                : $"Importacion {r.ImportacionId}: {r.FilasLeidas} leidas, {r.FilasNuevas} nuevas, " +
                  $"{r.FilasExistentes} ya cargadas, {r.FilasRechazadas} rechazadas.");
            return 0;
        case "--sincronizar-cronos":
            Console.WriteLine(await scope.ServiceProvider.GetRequiredService<ImportadorCronos>().ImportarAsync(CancellationToken.None));
            return 0;
        case "--fichadas-cronos":
            // Los relojes tienen que estar sincronizados antes de asignarles fichadas.
            Console.WriteLine(await scope.ServiceProvider.GetRequiredService<ImportadorCronos>().ImportarAsync(CancellationToken.None));
            Console.WriteLine(await scope.ServiceProvider.GetRequiredService<ImportadorFichadasCronos>()
                .ImportarAsync(completo: args.Contains("--completo"), CancellationToken.None));
            return 0;
        case "--plantillas-cronos":
            Console.WriteLine(await scope.ServiceProvider.GetRequiredService<ImportadorPlantillasCronos>().ImportarAsync(CancellationToken.None));
            return 0;
        case "--importar-vacaciones" when args.Length >= 2:
            var carpeta = args.Skip(2).FirstOrDefault(a => !a.StartsWith("--"));
            Console.WriteLine(await scope.ServiceProvider.GetRequiredService<ImportadorVacaciones>()
                .ImportarAsync(args[1], carpeta, aplicar: args.Contains("--aplicar")));
            return 0;
        case "--importar-legajos" when args.Length >= 2:
            Console.WriteLine(await scope.ServiceProvider.GetRequiredService<ImportadorLegajos>().ImportarAsync(args[1], aplicar: args.Contains("--aplicar")));
            return 0;
        default:
            Console.WriteLine("Uso: Asistencia.Conector [--migrar | --importar <csv> | --sincronizar-cronos | --fichadas-cronos [--completo]]");
            return 2;
    }
}

builder.Services.AddHostedService<ServicioLatido>();
builder.Services.AddHostedService<ServicioFichadas>();
builder.Services.AddHostedService<ServicioFichadasSucursales>();
builder.Services.AddHostedService<ServicioPingRelojes>();
builder.Services.AddHostedService<ServicioCronos>();
builder.Build().Run();
return 0;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Asistencia.Datos;

/// <summary>Solo para las herramientas de diseno (dotnet ef). La aplicacion usa la cadena de appsettings.</summary>
public class AsistenciaContextFactory : IDesignTimeDbContextFactory<AsistenciaContext>
{
    public AsistenciaContext CreateDbContext(string[] args)
    {
        var cadena = Environment.GetEnvironmentVariable("ASISTENCIA_DB")
            ?? "Host=localhost;Database=asistencia;Username=asistencia";
        return new AsistenciaContext(new DbContextOptionsBuilder<AsistenciaContext>()
            .UseNpgsql(cadena)
            .UseSnakeCaseNamingConvention()
            .Options);
    }
}

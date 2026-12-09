using System.Globalization;
using System.Text;
using System.Text.Json;
using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Conector;

/// <summary>
/// Completa los datos de legajo (nacimiento, sexo, CUIL, DNI, domicilio, telefono y el ingreso que falte) desde la
/// planilla de legajos de RRHH (Lega.xlsx, pasada a JSON con herramientas/legajos_a_json.py).
/// Cruza por legajo y confirma que sea la misma persona (DNI, o el apellido si Asis no tiene DNI); si no cruza por
/// legajo, prueba por DNI. Solo completa lo que esta vacio: nunca pisa un dato cargado. Las diferencias se informan
/// (legajo y campo, sin los datos) para que RRHH las revise. No da altas: la planilla trae tambien sucursales y egresados.
/// Sin aplicar, solo informa lo que haria.
/// </summary>
public sealed class ImportadorLegajos(AsistenciaContext db)
{
    public sealed record Fila(int Legajo, string? Apellido, string? Nombre, string? Dni, DateOnly? Nacimiento, string? Sexo, string? Cuil,
        string? Calle, string? Altura, string? CodigoPostal, string? Localidad, string? Telefono, DateOnly? Ingreso, DateOnly? Egreso, string? Sector);

    public async Task<string> ImportarAsync(string archivoJson, bool aplicar)
    {
        var filas = JsonSerializer.Deserialize<List<Fila>>(await File.ReadAllTextAsync(archivoJson), new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("El archivo está vacío.");
        var empleados = await db.Empleados.ToListAsync();
        var porLegajo = empleados.Where(e => int.TryParse(e.Legajo, out _)).GroupBy(e => int.Parse(e.Legajo!))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.Activo).ThenByDescending(e => e.Id).First());
        var porDni = filas.Where(f => Limpio(f.Dni) != null).GroupBy(f => Digitos(f.Dni)).ToDictionary(g => g.Key, g => g.OrderByDescending(f => f.Ingreso).First());
        var porLegajoPlanilla = filas.GroupBy(f => f.Legajo).ToDictionary(g => g.Key, g => g.First());

        int cruzan = 0, porDniOtroLegajo = 0;
        var completados = new Dictionary<string, int>();
        var diferencias = new SortedDictionary<string, List<string>>();
        var noEsLaMisma = new List<string>();
        var sinCruce = new List<string>();
        void Dif(string campo, Empleado e) { if (!diferencias.TryGetValue(campo, out var l)) diferencias[campo] = l = []; l.Add(e.Legajo ?? $"id {e.Id}"); }
        void Completo(string campo) => completados[campo] = completados.GetValueOrDefault(campo) + 1;

        foreach (var e in empleados.Where(e => e.Activo || e.FechaBaja >= DateOnly.FromDateTime(DateTime.Today).AddYears(-2)))
        {
            Fila? f = null;
            if (int.TryParse(e.Legajo, out var leg) && porLegajoPlanilla.TryGetValue(leg, out var candidata))
            {
                bool misma = Limpio(e.Documento) is string doc ? Digitos(doc) == Digitos(candidata.Dni) : MismoApellido(e.Apellido, candidata.Apellido);
                if (misma) f = candidata;
                else { noEsLaMisma.Add(e.Legajo!); continue; }
            }
            else if (Limpio(e.Documento) is string doc && porDni.TryGetValue(Digitos(doc), out var otra))
            {
                f = otra; porDniOtroLegajo++;
                Dif("cruza por DNI pero con otro legajo en la planilla", e);
            }
            if (f == null) { if (e.Activo) sinCruce.Add(e.Legajo ?? $"id {e.Id}"); continue; }
            cruzan++;

            // DNI y CUIL
            var dni = Limpio(f.Dni) is string d1 ? Digitos(d1) : null;
            if (dni != null)
            {
                if (Limpio(e.Documento) == null) { e.Documento = dni; Completo("DNI"); }
                else if (Digitos(e.Documento) != dni) Dif("DNI distinto", e);
            }
            var cuil = FormatoCuil(f.Cuil);
            if (cuil != null)
            {
                if (Limpio(e.Cuil) == null) { e.Cuil = cuil; Completo("CUIL"); }
                else if (Digitos(e.Cuil) != Digitos(cuil)) Dif("CUIL distinto", e);
            }
            // Datos personales
            if (f.Nacimiento is DateOnly nac)
            {
                if (e.FechaNacimiento == null) { e.FechaNacimiento = nac; Completo("nacimiento"); }
                else if (e.FechaNacimiento != nac) Dif("nacimiento distinto", e);
            }
            if (f.Sexo is "F" or "M" && e.Sexo == null) { e.Sexo = f.Sexo; Completo("sexo"); }
            var domicilio = Domicilio(f.Calle, f.Altura);
            if (domicilio != null && Limpio(e.Domicilio) == null)
            {
                e.Domicilio = Corto(domicilio, 150); Completo("domicilio");
                if (Limpio(e.Localidad) == null && Limpio(f.Localidad) is string loc) e.Localidad = Corto(Titulo(loc), 80);
                if (Limpio(e.CodigoPostal) == null && Limpio(f.CodigoPostal) is string cp) e.CodigoPostal = Corto(cp, 10);
            }
            if (Limpio(f.Telefono) is string tel && Limpio(e.Telefono) == null) { e.Telefono = Corto(tel, 40); Completo("teléfono"); }
            // Ingreso: solo si falta el real (el de Bragatex manda). Si difiere, se informa.
            if (f.Ingreso is DateOnly ing)
            {
                if (e.FechaIngreso == null)
                {
                    if (f.Egreso == null || f.Egreso < ing) { e.FechaIngreso = ing; Completo("ingreso real"); }
                    else Dif("sin ingreso en Asis y la planilla lo da como egresado", e);
                }
                else if (e.FechaIngreso != ing) Dif("ingreso distinto (queda el de Asis)", e);
            }
            if (e.Activo && f.Egreso is DateOnly egr && (f.Ingreso == null || egr >= f.Ingreso)) Dif("activo en Asis y egresado en la planilla", e);
            if (db.Entry(e).State == EntityState.Modified) e.ActualizadoEn = DateTime.UtcNow;
        }

        int cambiadas = db.ChangeTracker.Entries<Empleado>().Count(x => x.State == EntityState.Modified);
        if (aplicar) await db.SaveChangesAsync();

        var sb = new StringBuilder();
        sb.AppendLine(aplicar ? "IMPORTACION APLICADA" : "SIMULACION (no se guardo nada; para guardar, agregar --aplicar)");
        sb.AppendLine($"Planilla: {filas.Count} legajos. Personas de Asis que cruzan: {cruzan} ({porDniOtroLegajo} por DNI). Se completan datos de {cambiadas}.");
        foreach (var (campo, n) in completados.OrderByDescending(x => x.Value)) sb.AppendLine($"  completa {campo}: {n}");
        if (noEsLaMisma.Count > 0) sb.AppendLine($"Mismo legajo pero otra persona (no se toca): {noEsLaMisma.Count}: {string.Join(", ", noEsLaMisma)}");
        if (sinCruce.Count > 0) sb.AppendLine($"Activos de Asis que no están en la planilla: {sinCruce.Count}: {string.Join(", ", sinCruce)}");
        foreach (var (campo, legajos) in diferencias) sb.AppendLine($"Para revisar, {campo}: {legajos.Count}: {string.Join(", ", legajos)}");
        return sb.ToString();
    }

    static string? Limpio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    static string Digitos(string? s) => new((s ?? "").Where(char.IsDigit).ToArray());
    static string Corto(string s, int max) => s.Length > max ? s[..max] : s;

    static string? FormatoCuil(string? s)
    {
        var d = Digitos(s);
        return d.Length == 11 ? $"{d[..2]}-{d[2..10]}-{d[10]}" : null;
    }

    static string? Domicilio(string? calle, string? altura)
    {
        var c = Limpio(calle); var a = Limpio(altura);
        if (c == null) return null;
        return Titulo(a != null && a != "0" ? $"{c} {a}" : c);
    }

    /// <summary>"AV. COLON 1234" -> "Av. Colon 1234": se lee mejor en la ficha.</summary>
    static string Titulo(string s) => CultureInfo.GetCultureInfo("es-AR").TextInfo.ToTitleCase(s.Trim().ToLowerInvariant());

    static string Normal(string? s) => new(((s ?? "").Normalize(NormalizationForm.FormD)).Where(char.IsLetter).Select(char.ToUpperInvariant).ToArray());

    static bool MismoApellido(string? a, string? b)
    {
        var x = Normal(a); var y = Normal(b);
        if (x.Length == 0 || y.Length == 0) return false;
        int n = Math.Min(5, Math.Min(x.Length, y.Length));
        return x[..n] == y[..n];
    }
}

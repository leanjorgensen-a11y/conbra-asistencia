using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using Microsoft.EntityFrameworkCore;

namespace Asistencia.Web.Servicios;

/// <summary>
/// Padron de legajos que exporta sueldos (Excel sin titulos, columnas fijas: legajo, apellido, nombre, DNI, nacimiento, sexo,
/// CUIL, calle, altura, CP, localidad, telefono, ingreso, egreso, codigo de sector, sector). Es la fuente del legajo, que es
/// tambien el numero de usuario en los relojes de CrossChex.
/// <para>
/// Sucursales (el codigo de sector del padron coincide con un sector "BGX-codigo" de Asis): da de alta a quien falta (No ficha),
/// completa lo que falta, cambia el sector si cambio y da de baja a quien tiene egreso. Central (Cronos manda): solo completa los
/// datos que Asis no tiene (legajo, DNI, CUIL, nacimiento, domicilio...); no da altas, bajas ni cambia sectores.
/// </para>
/// </summary>
public sealed class PadronLegajos(AsistenciaContext db, Alcance alcance, Bajas bajas)
{
    public sealed record Persona(int Legajo, string Apellido, string Nombre, string Dni, string Cuil, DateOnly? Nacimiento,
        string? Domicilio, string? CodigoPostal, string? Localidad, string? Telefono, DateOnly? Ingreso, DateOnly? Egreso, int? CodigoSector, string Sector);

    public enum Accion { Alta, Completar, CambioSector, Baja, Aviso }

    public sealed record Cambio(Accion Accion, Persona Persona, int? EmpleadoId, string? EnAsis, string Detalle, int? SeccionId = null);

    /// <summary>Sectores de sucursales: el codigo de Asis es "BGX-" + el codigo del padron (el mismo de Bragatex).</summary>
    public const string PrefijoCodigo = "BGX-";

    /// <summary>
    /// Lee el Excel. Una persona puede tener varios legajos (reingresos): queda el actual (activo, o el ultimo ingreso).
    /// Devuelve tambien cuantas filas no se pudieron leer.
    /// </summary>
    public static (List<Persona> Personas, int Filas, int Ilegibles) Leer(List<List<string>> hoja)
    {
        var todas = new List<Persona>();
        int filas = 0, ilegibles = 0;
        foreach (var f in hoja)
        {
            string C(int i) => i < f.Count ? f[i].Trim() : "";
            if (f.All(string.IsNullOrWhiteSpace) || !int.TryParse(C(0), out var legajo)) continue; // titulos o filas vacias
            filas++;
            if (f.Count < 16 || legajo <= 0 || C(1).Length == 0) { ilegibles++; continue; }
            var dni = new string(C(3).Where(char.IsDigit).ToArray()).TrimStart('0');
            var cuil = new string(C(6).Where(char.IsDigit).ToArray());
            var calle = C(7); var altura = C(8).Replace(' ', ' ').Trim();
            todas.Add(new Persona(legajo, Mayus(C(1)), Mayus(C(2)), dni, cuil, LectorXlsx.Fecha(C(4)),
                Nulo(altura.Length > 0 && altura != "0" ? $"{calle} {altura}" : calle), Nulo(C(9)), Nulo(Mayus(C(10))), Nulo(C(11)),
                LectorXlsx.Fecha(C(12)), LectorXlsx.Fecha(C(13)), int.TryParse(C(14), out var cs) ? cs : null, C(15)));
        }
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        bool Activa(Persona p) => p.Egreso == null || p.Egreso > hoy;
        var personas = todas.GroupBy(p => p.Dni.Length > 0 ? p.Dni : "L" + p.Legajo)
            .Select(g => g.OrderByDescending(Activa).ThenByDescending(p => p.Ingreso).First()).ToList();
        return (personas, filas, ilegibles);
    }

    /// <summary>Que haria con cada persona. Nada se guarda.</summary>
    public async Task<List<Cambio>> PlanificarAsync(List<Persona> personas)
    {
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        var sectores = (await db.Secciones.AsNoTracking().Include(s => s.Asignacion).Where(s => s.Codigo.StartsWith(PrefijoCodigo)).ToListAsync())
            .Where(s => int.TryParse(s.Codigo[PrefijoCodigo.Length..], out _))
            .ToDictionary(s => int.Parse(s.Codigo[PrefijoCodigo.Length..]));
        var empleados = await (await alcance.PermitidosAsync()).Include(e => e.Seccion).Include(e => e.Asignacion).ToListAsync();
        var porLegajo = empleados.Where(e => int.TryParse(e.Legajo, out _)).GroupBy(e => int.Parse(e.Legajo!))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.Activo).First());
        var porDni = empleados.Where(e => !string.IsNullOrEmpty(e.Documento)).GroupBy(e => Digitos(e.Documento!).TrimStart('0'))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.Activo).First());

        // Ultima fichada de quienes estan activos en Asis y tienen egreso en el padron: si fichó despues, no se da la baja sola.
        var conEgreso = personas.Where(p => p.Egreso != null && p.Egreso <= hoy).ToList();
        var legajosEgreso = conEgreso.Select(p => p.Legajo).ToHashSet();
        var dniEgreso = conEgreso.Where(p => p.Dni.Length > 0).Select(p => p.Dni).ToHashSet();
        var candidatos = empleados.Where(e => e.Activo && ((int.TryParse(e.Legajo, out var l) && legajosEgreso.Contains(l))
            || (e.Documento != null && dniEgreso.Contains(Digitos(e.Documento).TrimStart('0'))))).Select(e => e.Id).ToList();
        var ultimaFichada = candidatos.Count == 0 ? [] : await db.FichadasEfectivas.AsNoTracking().Where(f => candidatos.Contains(f.EmpleadoId))
            .GroupBy(f => f.EmpleadoId).Select(g => new { g.Key, Ultima = g.Max(f => f.FechaHora) }).ToDictionaryAsync(x => x.Key, x => x.Ultima);
        // Baja por egreso, salvo que haya fichado despues (reingreso que el padron todavia no tiene, o un error): queda para revisar.
        Cambio BajaOAviso(Persona p, Empleado e, string? enAsis, List<string> faltan) =>
            ultimaFichada.TryGetValue(e.Id, out var u) && DateOnly.FromDateTime(u) > p.Egreso!.Value
                ? new(Accion.Aviso, p, e.Id, enAsis, $"Egreso el {p.Egreso:dd/MM/yyyy} según el padrón, pero fichó después (última fichada: {u:dd/MM/yyyy HH:mm}). Revisalo antes de darle la baja.")
                : new(Accion.Baja, p, e.Id, enAsis, $"Egreso el {p.Egreso:dd/MM/yyyy}" + (faltan.Count > 0 ? "; completa: " + string.Join(", ", faltan) : ""));

        var cambios = new List<Cambio>();
        foreach (var p in personas)
        {
            bool activa = p.Egreso == null || p.Egreso > hoy;
            var sector = p.CodigoSector is int cs ? sectores.GetValueOrDefault(cs) : null;
            porLegajo.TryGetValue(p.Legajo, out var e);
            if (e == null && p.Dni.Length > 0) porDni.TryGetValue(p.Dni, out e);
            string? enAsis = e == null ? null : $"{e.Apellido}, {e.Nombre}" + (e.Legajo != null ? $" (legajo {e.Legajo})" : "");
            var faltan = e == null ? [] : Faltantes(e, p);

            // Encontrada solo por el legajo: tiene que ser la misma persona (mismo DNI o, si Asis no lo tiene, algun apellido en
            // comun). Si no, el legajo esta mal cargado en algun lado (paso con dos legajos de Cronos): no se toca nada.
            if (e != null && !(p.Dni.Length > 0 && Digitos(e.Documento ?? "").TrimStart('0') == p.Dni) && OtraPersona(e, p))
            {
                cambios.Add(new(Accion.Aviso, p, e.Id, enAsis, string.IsNullOrEmpty(e.Documento)
                    ? $"El legajo {p.Legajo} en Asis es de otra persona (apellido distinto): puede estar mal cargado en Cronos o en el padrón. No se toca."
                    : $"El legajo {p.Legajo} en Asis tiene otro DNI: puede estar mal cargado en Cronos o en el padrón. No se toca."));
                continue;
            }

            if (e != null && int.TryParse(e.Legajo, out var legAsis) && legAsis != p.Legajo)
            {
                if (activa) cambios.Add(new(Accion.Aviso, p, e.Id, enAsis, $"En Asis tiene otro legajo ({e.Legajo}); en el padrón, {p.Legajo}."));
                continue;
            }
            if (sector == null)
            {
                // Central (o un sector que Asis no tiene): no se dan altas ni se cambian sectores (lo trae Cronos), pero si se
                // da la baja de quien egresó (la baja desde Asis manda sobre Cronos) y se completan los datos que faltan.
                if (e != null && !activa && e.Activo) cambios.Add(BajaOAviso(p, e, enAsis, faltan));
                else if (e != null && faltan.Count > 0) cambios.Add(new(Accion.Completar, p, e.Id, enAsis, "Completa: " + string.Join(", ", faltan)));
                else if (e == null && activa)
                    cambios.Add(new(Accion.Aviso, p, null, null, p.CodigoSector is int c && c > 0 && LooksSucursal(p.Sector)
                        ? $"No está en Asis y el sector \"{p.Sector}\" ({c}) no es una sucursal de Asis: crealo con el código {PrefijoCodigo}{c}."
                        : $"No está en Asis (sector {p.Sector}, de central: darlo de alta en Asis)."));
                continue;
            }
            if (e == null)
            {
                if (activa) cambios.Add(new(Accion.Alta, p, null, null, $"Alta en {sector.Asignacion?.Nombre ?? "Asis"}, {sector.Descripcion} (no ficha)", sector.Id));
                continue;
            }
            if (e.AsignacionId != null && e.AsignacionId != sector.AsignacionId)
            {
                if (activa) cambios.Add(new(Accion.Aviso, p, e.Id, enAsis, $"En Asis está en {e.Asignacion?.Nombre} ({e.Seccion?.Descripcion}); en el padrón, en {p.Sector}. Si pasó a sucursales, cambiale la asignación desde su ficha."));
                else if (e.Activo) cambios.Add(BajaOAviso(p, e, enAsis, faltan));
                else if (faltan.Count > 0) cambios.Add(new(Accion.Completar, p, e.Id, enAsis, "Completa: " + string.Join(", ", faltan)));
                continue;
            }
            if (!activa)
            {
                if (e.Activo) cambios.Add(BajaOAviso(p, e, enAsis, faltan));
                else if (faltan.Count > 0) cambios.Add(new(Accion.Completar, p, e.Id, enAsis, "Completa: " + string.Join(", ", faltan)));
                continue;
            }
            if (!e.Activo) { cambios.Add(new(Accion.Aviso, p, e.Id, enAsis, "En Asis está dado de baja y en el padrón sigue activo: si corresponde, reactivalo desde su ficha.")); continue; }
            if (e.SeccionId != sector.Id)
                cambios.Add(new(Accion.CambioSector, p, e.Id, enAsis, $"{e.Seccion?.Descripcion ?? "sin sector"} → {sector.Descripcion}" + (faltan.Count > 0 ? "; completa: " + string.Join(", ", faltan) : ""), sector.Id));
            else if (faltan.Count > 0)
                cambios.Add(new(Accion.Completar, p, e.Id, enAsis, "Completa: " + string.Join(", ", faltan)));
        }
        return cambios;
    }

    /// <summary>Aplica lo planificado. Las bajas pasan por el servicio de bajas (mismo registro que desde el panel).</summary>
    public async Task<(int Altas, int Completados, int Sectores, int Bajas)> AplicarAsync(List<Cambio> cambios)
    {
        var ahora = DateTime.UtcNow;
        var usuario = $"{alcance.NombreUsuario} (padrón de legajos)";
        var usados = (await db.Empleados.Select(e => e.NumeroReloj).ToListAsync()).ToHashSet();
        int siguiente = Math.Min(Pages.Contratos.ImportarModel.NumeroRelojAltasSinLegajo, usados.DefaultIfEmpty(0).Min()) - 1;
        int NumeroSinReloj(int legajo)
        {
            int n = usados.Contains(-legajo) ? siguiente-- : -legajo;
            usados.Add(n);
            return n;
        }
        var secciones = await db.Secciones.AsNoTracking().ToDictionaryAsync(s => s.Id);

        int altas = 0, completados = 0, sectoresCambiados = 0;
        foreach (var c in cambios.Where(c => c.Accion == Accion.Alta && c.SeccionId != null))
        {
            var p = c.Persona;
            var e = new Empleado
            {
                NumeroReloj = NumeroSinReloj(p.Legajo), NoFicha = true, Activo = true,
                SeccionId = c.SeccionId, AsignacionId = secciones[c.SeccionId!.Value].AsignacionId, SectorDesdeAsis = true,
                FechaAlta = p.Ingreso, FechaIngreso = p.Ingreso,
                EstadoCambiadoPor = usuario, EstadoCambiadoEn = ahora, CreadoEn = ahora, ActualizadoEn = ahora,
            };
            Completar(e, p);
            db.Empleados.Add(e);
            Traslados.PeriodoInicial(db, e, p.Ingreso ?? EmpleadoAsignacion.Siempre, usuario);
            // Sucursal ya habilitada para fichar en Asis: entra fichando con el horario de su sucursal.
            FichaPorSector.PrepararAlta(db, e, secciones[c.SeccionId.Value], usuario, ahora, usados);
            altas++;
        }
        bool Toca(Cambio c) => c.Accion is Accion.Completar or Accion.CambioSector or Accion.Baja && c.EmpleadoId != null;
        var ids = cambios.Where(Toca).Select(c => c.EmpleadoId!.Value).ToList();
        var existentes = await db.Empleados.Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id);
        foreach (var c in cambios.Where(Toca))
        {
            if (!existentes.TryGetValue(c.EmpleadoId!.Value, out var e)) continue;
            if (Completar(e, c.Persona) > 0) completados++;
            // Sin reloj y con numero provisorio (alta desde una planilla): pasa a usar el legajo, como los demas "No ficha".
            if (e.NoFicha && e.NumeroReloj <= Pages.Contratos.ImportarModel.NumeroRelojAltasSinLegajo && !usados.Contains(-c.Persona.Legajo))
            {
                usados.Remove(e.NumeroReloj); e.NumeroReloj = -c.Persona.Legajo; usados.Add(e.NumeroReloj);
            }
            if (c.Accion == Accion.CambioSector && c.SeccionId != null && e.SeccionId != c.SeccionId)
            {
                e.SeccionId = c.SeccionId; e.SectorDesdeAsis = true; sectoresCambiados++;
            }
            // Ahora tiene legajo (o cambio a una sucursal habilitada): si su sucursal ya ficha en Asis, pasa a fichar.
            if (e.Activo && e.NoFicha && c.Accion != Accion.Baja && e.SeccionId is int sid && secciones.TryGetValue(sid, out var sector))
                FichaPorSector.PrepararAlta(db, e, sector, usuario, ahora, usados);
            e.ActualizadoEn = ahora;
        }
        await db.SaveChangesAsync();

        int bajasDadas = 0;
        foreach (var g in cambios.Where(c => c.Accion == Accion.Baja && c.EmpleadoId != null && c.Persona.Egreso != null).GroupBy(c => c.Persona.Egreso!.Value))
            bajasDadas += await bajas.DarDeBajaAsync(g.Select(c => c.EmpleadoId!.Value).ToList(), g.Key, "Egreso (padrón de legajos)");
        return (altas, completados, sectoresCambiados, bajasDadas);
    }

    /// <summary>Con DNI distinto, o sin DNI en Asis y sin ningun apellido en comun.</summary>
    private static bool OtraPersona(Empleado e, Persona p)
    {
        if (!string.IsNullOrEmpty(e.Documento) && p.Dni.Length > 0) return Digitos(e.Documento).TrimStart('0') != p.Dni;
        var asis = Seccion.Clave(e.Apellido).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var padron = Seccion.Clave(p.Apellido).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return asis.Length > 0 && padron.Length > 0 && !asis.Intersect(padron).Any();
    }

    /// <summary>Lo que Asis no tiene y el padron si. Nunca pisa un dato cargado.</summary>
    private static List<string> Faltantes(Empleado e, Persona p)
    {
        var l = new List<string>();
        if (MismoNombreOtroCorte(e, p)) l.Add("apellido y nombre");
        if (string.IsNullOrEmpty(e.Legajo)) l.Add("legajo");
        if (string.IsNullOrEmpty(e.Documento) && p.Dni.Length > 0) l.Add("DNI");
        if (string.IsNullOrEmpty(e.Cuil) && CuilFormateado(p.Cuil) != null) l.Add("CUIL");
        if (e.FechaNacimiento == null && p.Nacimiento != null) l.Add("nacimiento");
        if (string.IsNullOrEmpty(e.Sexo) && SexoDelCuil(p.Cuil) != null) l.Add("sexo");
        if (string.IsNullOrEmpty(e.Domicilio) && p.Domicilio != null) l.Add("domicilio");
        if (string.IsNullOrEmpty(e.Localidad) && p.Localidad != null) l.Add("localidad");
        if (string.IsNullOrEmpty(e.CodigoPostal) && p.CodigoPostal != null) l.Add("CP");
        if (string.IsNullOrEmpty(e.Telefono) && p.Telefono != null) l.Add("teléfono");
        if (e.FechaIngreso == null && p.Ingreso != null) l.Add("ingreso");
        return l;
    }

    private static int Completar(Empleado e, Persona p)
    {
        int n = Faltantes(e, p).Count;
        if (string.IsNullOrEmpty(e.Apellido) || MismoNombreOtroCorte(e, p)) { e.Apellido = p.Apellido; e.Nombre = p.Nombre; }
        if (string.IsNullOrEmpty(e.Nombre)) e.Nombre = p.Nombre;
        if (string.IsNullOrEmpty(e.Legajo)) e.Legajo = Pages.EmpleadoAltaModel.FormatoLegajo(p.Legajo);
        if (string.IsNullOrEmpty(e.Documento) && p.Dni.Length > 0) e.Documento = p.Dni;
        if (string.IsNullOrEmpty(e.Cuil)) e.Cuil = CuilFormateado(p.Cuil);
        e.FechaNacimiento ??= p.Nacimiento;
        if (string.IsNullOrEmpty(e.Sexo)) e.Sexo = SexoDelCuil(p.Cuil);
        if (string.IsNullOrEmpty(e.Domicilio)) e.Domicilio = p.Domicilio;
        if (string.IsNullOrEmpty(e.Localidad)) e.Localidad = p.Localidad;
        if (string.IsNullOrEmpty(e.CodigoPostal)) e.CodigoPostal = p.CodigoPostal;
        if (string.IsNullOrEmpty(e.Telefono)) e.Telefono = p.Telefono;
        e.FechaIngreso ??= p.Ingreso;
        return n;
    }

    /// <summary>
    /// Las mismas palabras pero cortadas en otro lugar ("CANTERO, GONZALEZ GONZALO" contra "CANTERO GONZALEZ, GONZALO"): pasa con
    /// las altas desde la planilla de contratos, que trae todo junto. Manda el padron. Si las palabras no son las mismas, no se toca.
    /// </summary>
    private static bool MismoNombreOtroCorte(Empleado e, Persona p)
    {
        static string[] Palabras(string? s) => Seccion.Clave(s).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var asis = Palabras(e.Apellido).Concat(Palabras(e.Nombre)).ToArray();
        var padron = Palabras(p.Apellido).Concat(Palabras(p.Nombre)).ToArray();
        return asis.Length > 0 && asis.SequenceEqual(padron) && Seccion.Clave(e.Apellido) != Seccion.Clave(p.Apellido);
    }

    private static string? CuilFormateado(string d) =>
        d.Length == 11 && Pages.EmpleadoModel.CuilValido(d) ? $"{d[..2]}-{d[2..10]}-{d[10]}" : null;

    /// <summary>20, 23 y 24: varon; 27: mujer (el padron trae 0/1 sin aclarar cual es cual).</summary>
    private static string? SexoDelCuil(string d) => d.Length == 11 ? d[..2] switch { "20" or "23" or "24" => "M", "27" => "F", _ => null } : null;

    private static bool LooksSucursal(string sector) => sector.StartsWith("CABA", StringComparison.OrdinalIgnoreCase);
    private static string Digitos(string s) => new(s.Where(char.IsDigit).ToArray());
    private static string Mayus(string s) => string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
    private static string? Nulo(string? s) => string.IsNullOrWhiteSpace(s) || s.Trim().Equals("NULL", StringComparison.OrdinalIgnoreCase) ? null : s.Trim();
}

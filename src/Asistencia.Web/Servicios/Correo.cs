using Asistencia.Datos;
using Asistencia.Datos.Entidades;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Asistencia.Web.Servicios;

/// <summary>Envio de correos con el servidor configurado en Configuracion > Correo.</summary>
public sealed class Correo(ConfiguracionSistema configuracion, Proteccion proteccion, AsistenciaContext db, Alcance alcance)
{
    /// <summary>Envia y deja constancia en correos_enviados (salga bien o mal). Si falla, relanza el error.</summary>
    public async Task EnviarAsync(IEnumerable<string> destinatarios, string asunto, string html,
        IEnumerable<(string Nombre, byte[] Contenido, string Tipo)>? adjuntos = null, CancellationToken ct = default,
        string origen = OrigenCorreo.Prueba, int? informeProgramadoId = null)
    {
        var lista = destinatarios.ToList();
        var registro = new CorreoEnviado
        {
            EnviadoEn = DateTime.UtcNow, Asunto = Corto(asunto, 300), Destinatarios = Corto(string.Join(", ", lista), 500), Origen = origen,
            InformeProgramadoId = informeProgramadoId, Usuario = origen == OrigenCorreo.Programado ? null : alcance.NombreUsuario,
        };
        try
        {
            await MandarAsync(lista, asunto, html, adjuntos, ct);
            registro.Ok = true;
            registro.Resultado = $"Enviado a {lista.Count} {(lista.Count == 1 ? "destinatario" : "destinatarios")}.";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            registro.Resultado = Corto(ex.Message, 300);
            throw;
        }
        finally
        {
            db.CorreosEnviados.Add(registro);
            await db.SaveChangesAsync(CancellationToken.None);
        }
    }

    private static string Corto(string s, int max) => s.Length > max ? s[..max] : s;

    private async Task MandarAsync(List<string> destinatarios, string asunto, string html,
        IEnumerable<(string Nombre, byte[] Contenido, string Tipo)>? adjuntos, CancellationToken ct)
    {
        var cfg = await configuracion.ObtenerAsync();
        if (!cfg.CorreoConfigurado) throw new InvalidOperationException("El correo no está configurado (Configuración > Correo).");

        var mensaje = new MimeMessage();
        mensaje.From.Add(new MailboxAddress(cfg.NombreProducto, cfg.CorreoRemitente!));
        foreach (var d in destinatarios) mensaje.To.Add(MailboxAddress.Parse(d));
        mensaje.Subject = asunto;
        var cuerpo = new BodyBuilder { HtmlBody = html };
        foreach (var (nombre, contenido, tipo) in adjuntos ?? []) cuerpo.Attachments.Add(nombre, contenido, ContentType.Parse(tipo));
        mensaje.Body = cuerpo.ToMessageBody();

        using var smtp = new SmtpClient { Timeout = 30_000 };
        var seguridad = cfg.SmtpSeguridad switch
        {
            "SSL" => SecureSocketOptions.SslOnConnect,
            "NINGUNA" => SecureSocketOptions.None,
            _ => SecureSocketOptions.StartTls,
        };
        await smtp.ConnectAsync(cfg.SmtpServidor!, cfg.SmtpPuerto, seguridad, ct);
        var clave = proteccion.Descifrar(cfg.SmtpClaveCifrada);
        if (!string.IsNullOrEmpty(cfg.SmtpUsuario) && clave != null) await smtp.AuthenticateAsync(cfg.SmtpUsuario, clave, ct);
        await smtp.SendAsync(mensaje, ct);
        await smtp.DisconnectAsync(true, ct);
    }

    public static List<string> Direcciones(string texto) =>
        texto.Split([',', ';', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
             .Where(d => MailboxAddress.TryParse(d, out _) && d.Contains('@')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Cuerpo HTML del correo de un informe: resumen y tabla (hasta 300 filas; el resto va en el Excel adjunto).</summary>
    public static string Html(TablaInforme t, string producto)
    {
        static string E(string s) => System.Net.WebUtility.HtmlEncode(s);
        var sb = new System.Text.StringBuilder();
        sb.Append($"<div style='font-family:Segoe UI,Arial,sans-serif;color:#1d2733'><h2 style='margin:0'>{E(t.Titulo)}</h2><p style='color:#5b6675;margin-top:4px'>{E(t.Periodo)}</p>");
        foreach (var r in t.Resumen) sb.Append($"<p style='margin:2px 0'><b>{E(r)}</b></p>");
        if (t.Filas.Count == 0) sb.Append("<p>No hay nada para mostrar en este período.</p>");
        else
        {
            sb.Append("<table style='border-collapse:collapse;font-size:13px;margin-top:10px'><tr>");
            foreach (var c in t.Columnas) sb.Append($"<th style='text-align:left;background:#eef2f7;padding:6px 8px;border:1px solid #dde3ea'>{E(c)}</th>");
            sb.Append("</tr>");
            foreach (var f in t.Filas.Take(300))
            {
                sb.Append("<tr>");
                foreach (var v in f) sb.Append($"<td style='padding:5px 8px;border:1px solid #dde3ea'>{E(v)}</td>");
                sb.Append("</tr>");
            }
            sb.Append("</table>");
            if (t.Filas.Count > 300) sb.Append($"<p>Se muestran 300 de {t.Filas.Count} filas. El informe completo va en el Excel adjunto.</p>");
        }
        sb.Append($"<p style='color:#5b6675;font-size:12px;margin-top:16px'>Enviado automáticamente por {E(producto)}.</p></div>");
        return sb.ToString();
    }
}

using System.Globalization;
using Asistencia.Datos;
using Asistencia.Datos.Calculo;
using Asistencia.Datos.Entidades;
using Asistencia.Web.Servicios;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;

// appsettings.json se busca junto al ejecutable, aunque se lo invoque desde otra carpeta.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});
builder.Host.UseWindowsService(o => o.ServiceName = "Asistencia.Web");

// Todo lo que se guarda desde el panel queda en la auditoria (Servicios/Auditor.cs).
builder.Services.AddScoped<Operador>();
builder.Services.AddScoped<AuditoriaInterceptor>();
builder.Services.AddScoped<Auditor>();
builder.Services.AddDbContext<AsistenciaContext>((sp, o) => o
    .UseNpgsql(builder.Configuration.GetConnectionString("Asistencia"))
    .UseSnakeCaseNamingConvention()
    .AddInterceptors(sp.GetRequiredService<AuditoriaInterceptor>()));
builder.Services.AddScoped<ConsultaDias>();
builder.Services.AddScoped<ResolutorHorarios>();
builder.Services.AddScoped<Bajas>();
builder.Services.AddScoped<Enrolamientos>();
builder.Services.AddScoped<Vacaciones>();
builder.Services.AddScoped<Contratos>();
builder.Services.AddScoped<PadronLegajos>();
builder.Services.AddScoped<FichaPorSector>();
builder.Services.AddScoped<Traslados>();
builder.Services.AddScoped<Sanciones>();
builder.Services.AddScoped<LiquidacionHoras>();
builder.Services.AddScoped<Alcance>();
builder.Services.AddScoped<FeriadosPersona>();
builder.Services.AddScoped<EstadoDia>();
builder.Services.AddScoped<GeneradorInformes>();
builder.Services.AddScoped<Correo>();
builder.Services.AddHostedService<EnvioInformes>();
builder.Services.AddScoped<ConfiguracionSistema>();
builder.Services.AddScoped<EstadoSistema>();
Proteccion.Registrar(builder.Services, builder.Configuration);
builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();

builder.Services.AddIdentity<Usuario, IdentityRole>(o =>
    {
        o.Password.RequiredLength = 8;
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequireUppercase = false;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.User.RequireUniqueEmail = false;
    })
    .AddEntityFrameworkStores<AsistenciaContext>()
    .AddDefaultTokenProviders()
    .AddErrorDescriber<ErroresIdentityEnEspanol>();
// Cambiar la clave, cerrar las otras sesiones o deshabilitar a alguien corta sus sesiones abiertas en un minuto como maximo.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));
builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Ingresar";
    o.AccessDeniedPath = "/SinPermiso";
    o.ExpireTimeSpan = TimeSpan.FromHours(10);
    o.SlidingExpiration = true;
    o.Cookie.Name = "asistencia";
});

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Politicas.Administrar, p => p.RequireRole(Perfiles.Administrador))
    .AddPolicy(Politicas.CorregirFichadas, p => p.RequireRole(Perfiles.Administrador, Perfiles.Rrhh))
    .AddPolicy(Politicas.CargarNovedades, p => p.RequireRole(Perfiles.Administrador, Perfiles.Rrhh, Perfiles.Encargado))
    .AddPolicy(Politicas.GestionarRelojes, p => p.RequireRole(Perfiles.Administrador, Perfiles.Enrolador))
    .AddPolicy(Politicas.VerSistema, p => p.RequireRole(Perfiles.Administrador))
    .AddPolicy(Politicas.VerRelojes, p => p.RequireRole(Perfiles.Administrador, Perfiles.Rrhh, Perfiles.Enrolador))
    .AddPolicy(Politicas.Enrolar, p => p.RequireRole(Perfiles.Administrador, Perfiles.Rrhh, Perfiles.Enrolador));

builder.Services.AddRazorPages(o =>
{
    o.Conventions.AuthorizeFolder("/");
    o.Conventions.AllowAnonymousToPage("/Ingresar");
    o.Conventions.AllowAnonymousToPage("/Error");
    o.Conventions.AuthorizeFolder("/Usuarios", Politicas.Administrar);
    o.Conventions.AuthorizeFolder("/Auditoria", Politicas.Administrar);
    o.Conventions.AuthorizeFolder("/Sistema", Politicas.VerSistema);
    o.Conventions.AuthorizeFolder("/Gestion", Politicas.GestionarRelojes);
    // Configuracion es de RRHH, salvo la lista de relojes, que tambien ve el Enrolador (las politicas de carpeta y de pagina se suman).
    o.Conventions.AddFolderApplicationModelConvention("/Configuracion", m =>
        m.EndpointMetadata.Add(new Microsoft.AspNetCore.Authorization.AuthorizeAttribute(
            m.ViewEnginePath == "/Configuracion/Relojes" ? Politicas.VerRelojes : Politicas.CorregirFichadas)));
    o.Conventions.AuthorizePage("/EmpleadoAlta", Politicas.CorregirFichadas);
    o.Conventions.AuthorizePage("/PadronLegajos", Politicas.CorregirFichadas);
    o.Conventions.AuthorizePage("/Enrolamiento", Politicas.Enrolar);
    o.Conventions.AuthorizeFolder("/Vacaciones", Politicas.CorregirFichadas);
    o.Conventions.AuthorizeFolder("/Contratos", Politicas.CorregirFichadas);
    o.Conventions.AuthorizeFolder("/Sanciones", Politicas.CorregirFichadas);
    o.Conventions.AuthorizePage("/Configuracion/General", Politicas.Administrar);
    o.Conventions.AuthorizePage("/Configuracion/Correo", Politicas.Administrar);
    o.Conventions.AuthorizePage("/Configuracion/RelojEditar", Politicas.Administrar);
    o.Conventions.AuthorizePage("/Configuracion/SectorEditar", Politicas.Administrar);
    o.Conventions.AllowAnonymousToPage("/Marca");
});

// Comando de mantenimiento: crea (o restablece) un usuario administrador y los perfiles.
//   Asistencia.Web.exe --crear-admin
if (args.Contains("--crear-admin"))
{
    using var app0 = builder.Build();
    await using var scope = app0.Services.CreateAsyncScope();
    await CrearAdministrador.EjecutarAsync(scope.ServiceProvider);
    return;
}

var app = builder.Build();

var cultura = new CultureInfo("es-AR");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(cultura),
    SupportedCultures = [cultura],
    SupportedUICultures = [cultura],
});

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Error");

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
// El Enrolador solo usa Gestion de relojes: cualquier otra pagina (inicio al ingresar, empleados...) lo lleva al tablero de relojes.
app.Use(async (ctx, next) =>
{
    if (ctx.User.IsInRole(Perfiles.Enrolador)
        && ctx.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.RazorPages.PageActionDescriptor>() is { } pagina
        && !Perfiles.PaginaDeEnrolador(pagina.ViewEnginePath))
    {
        ctx.Response.Redirect("/Gestion/Tablero");
        return;
    }
    await next();
});
// Estilos, scripts e iconos (incluidos en el sistema, no dependen de internet).
app.MapStaticAssets();
app.MapRazorPages().WithStaticAssets();

// Los perfiles existen siempre (la primera vez se crean solos).
await using (var scope = app.Services.CreateAsyncScope())
{
    var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    foreach (var perfil in Perfiles.Todos)
        if (!await roles.RoleExistsAsync(perfil))
            await roles.CreateAsync(new IdentityRole(perfil));
}

app.Run();

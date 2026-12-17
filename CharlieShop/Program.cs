
using CharlieShop.Data;
using CharlieShop.Models;
using CharlieShop.Services;
using CharlieShop.Services.Tools;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Localization;
using System.Globalization;
using System.Threading.RateLimiting;
using CharlieShop.Services.Chatbot_Analytics;

var builder = WebApplication.CreateBuilder(args);

// Base de datos y repositorios.
builder.Services.AddScoped<DbConnection>();
builder.Services.AddScoped<AsistenteRepository>();

// Correo electrónico.
builder.Services.Configure<EmailSettings>(
    builder.Configuration.GetSection("EmailSettings"));

builder.Services.AddScoped<EmailService>();

// Motor de analítica del chatbot Charlie.
builder.Services.AddScoped<AnaliticaIntentService>();
builder.Services.AddScoped<AnaliticaTools>();
builder.Services.AddScoped<AnaliticaResponseService>();

// Limitación de solicitudes para endpoints públicos sensibles.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(5),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

// Servicio de almacenamiento de imagenes.
builder.Services.AddScoped<ImagenProductoService>();

// Servicios de respaldos.
builder.Services.AddScoped<BackupService>();
builder.Services.AddHostedService<BackupSchedulerService>();
builder.Services.AddHostedService<BackupRetentionService>();

// Autenticación y autorización.
builder.Services.AddAuthentication(
    CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
    });

builder.Services.AddAuthorization();

// MVC.
builder.Services.AddControllersWithViews();

// Ollama y asistente.
builder.Services.AddHttpClient<AsistenteService>(client =>
{
    client.BaseAddress = new Uri("http://localhost:11434/");
    client.Timeout = TimeSpan.FromMinutes(3);
});

builder.Services.AddScoped<AsistenteConversationService>();

// Herramientas de productos e inventario.
builder.Services.AddScoped<ProductoTools>();
builder.Services.AddScoped<InventarioTools>();
builder.Services.AddScoped<MovimientoInventarioTools>();

// Herramientas de ventas y clientes.
builder.Services.AddScoped<VentaTools>();
builder.Services.AddScoped<ClienteTools>();

// Herramientas de cuentas por cobrar y pagos.
builder.Services.AddScoped<CuentaPorCobrarTools>();
builder.Services.AddScoped<PagoTools>();

// Herramientas administrativas.
builder.Services.AddScoped<NotificacionTools>();
builder.Services.AddScoped<UsuarioTools>();
builder.Services.AddScoped<RespaldoTools>();

// Reportes.
builder.Services.AddScoped<ReportesTools>();

// Servicios del asistente y consultas dinámicas.
builder.Services.AddScoped<DatabaseSchemaService>();
builder.Services.AddScoped<SqlQueryValidator>();
builder.Services.AddScoped<DynamicQueryService>();
builder.Services.AddScoped<AsistenteConversationService>();

var app = builder.Build();

// Configuración regional de Costa Rica.
var cultura = new CultureInfo("es-CR");

app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(cultura),
    SupportedCultures = new[] { cultura },
    SupportedUICultures = new[] { cultura }
});

// Manejo de errores en todos los entornos.
app.UseExceptionHandler("/Home/Error");

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

// Páginas personalizadas para códigos HTTP.
app.UseStatusCodePagesWithReExecute("/Home/NotFound");

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

// Ruta de Dashboard.
app.MapControllerRoute(
    name: "dashboard",
    pattern: "Dashboard",
    defaults: new
    {
        controller = "Dashboard",
        action = "Index"
    });

// Ruta predeterminada de Usuarios.
app.MapControllerRoute(
    name: "usuarios",
    pattern: "Usuarios/{action=Index}/{id?}",
    defaults: new { controller = "Usuarios" });

// Ruta predeterminada de Inventario.
app.MapControllerRoute(
    name: "inventario",
    pattern: "Inventario/{action=Index}/{id?}",
    defaults: new { controller = "Inventario" });

// Ruta general.
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Login}/{id?}");

app.Run();

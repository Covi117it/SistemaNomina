using backend.Application.Features.Empleados.Queries;
using backend.Application.Features.Nomina.Commands;
using backend.Application.Features.Nomina.Queries;
using backend.Data;
using backend.Endpoints;  
using backend.Services;  
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;    

var builder = WebApplication.CreateBuilder(args);
var port = Environment.GetEnvironmentVariable("PORT") ?? "5289";
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
ServerVersion serverVersion;
try
{
    serverVersion = ServerVersion.AutoDetect(connectionString);
}
catch
{
    serverVersion = new MySqlServerVersion(new Version(8, 0, 35));
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseMySql(connectionString, serverVersion));
builder.Services.AddScoped<IExcelService, ExcelService>();
builder.Services.AddScoped<IExcelExportService, ExcelExportService>();
builder.Services.AddScoped<IPdfService, PdfService>();
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddScoped<IEmpleadoService, EmpleadoService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IMariaDbBackupService, MariaDbBackupService>();
builder.Services.AddSingleton<ICryptoService, CryptoService>();
builder.Services.AddScoped<PreviewQuincenaQueryHandler>();
builder.Services.AddScoped<ProcesarQuincenaCommandHandler>();
builder.Services.AddScoped<ObtenerHistoricoQueryHandler>();
builder.Services.AddScoped<ObtenerEventosCalendarioQueryHandler>();
builder.Services.AddScoped<CrearEventoCommandHandler>();
builder.Services.AddScoped<EditarEventoCommandHandler>();
builder.Services.AddScoped<EliminarEventoCommandHandler>();
builder.Services.AddScoped<EnviarVolantesCommandHandler>();
builder.Services.AddScoped<ObtenerExportacionNominaQueryHandler>();
builder.Services.AddScoped<ObtenerExportacionEmpleadosQueryHandler>();
builder.Services.AddHttpClient();
builder.Services.AddMemoryCache();
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
});

builder.Services.AddValidation();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("LoginLimiter", httpContext =>
    {
        var clientIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous";
        return RateLimitPartition.GetFixedWindowLimiter(clientIp, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowTauriApp", policy =>
    {
        policy.SetIsOriginAllowed(origin =>
        {
            if (string.IsNullOrWhiteSpace(origin)) return false;
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri)) return false;

            bool esTauriLocalhost = uri.Host.Equals("tauri.localhost", StringComparison.OrdinalIgnoreCase)
                && (uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)
                    || uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase));

            bool esTauriScheme = uri.Scheme.Equals("tauri", StringComparison.OrdinalIgnoreCase)
                && uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase);

            bool esDevLocal = (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                    || uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase))
                && (uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
                    || uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase));

            return esTauriLocalhost || esTauriScheme || esDevLocal;
        })
        .AllowAnyHeader()
        .AllowAnyMethod()
        .WithExposedHeaders("Content-Disposition");
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "API Sistema de Nómina v1");
        c.RoutePrefix = "swagger";
    });
}

app.UseForwardedHeaders();
app.UseResponseCompression();
app.UseCors("AllowTauriApp");
app.UseRateLimiter();

app.Use(async (context, next) =>
{
    context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
    context.Response.Headers.Append("X-Frame-Options", "DENY");
    context.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
    context.Response.Headers.Append("Strict-Transport-Security", "max-age=31536000; includeSubDomains");
    context.Response.Headers.Remove("Server");
    await next();
});

app.MapGet("/api/health", async (AppDbContext dbContext, ILogger<Program> logger) => 
{
    try
    {
        bool canConnect = await dbContext.Database.CanConnectAsync();
        if (!canConnect)
        {
            return Results.Json(new 
            { 
                Status = "Starting", 
                Database = "Disconnected",
                Message = "El backend está activo, pero la base de datos aún no está disponible.",
                Timestamp = DateTime.Now 
            }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return Results.Ok(new 
        { 
            Status = "Online", 
            Database = "Connected",
            Message = "Backend y Base de Datos MariaDB funcionando correctamente", 
            Timestamp = DateTime.Now 
        });
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error al verificar la conexión con la base de datos en /api/health.");
        return Results.Json(new
        {
            Status = "Starting",
            Database = "Connecting",
            Message = "Conectando a la base de datos...",
            Timestamp = DateTime.UtcNow
        }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}).WithName("GetHealthCheck");

// Registro de endpoints
app.MapEmpleadosEndPoints();
app.MapNominaEndpoints(); 
app.MapConfigEndpoints();
app.MapAuthEndpoints();
app.MapUsuariosEndpoints();

// Inicialización de la base de datos
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await DbInitializer.SeedAsync(dbContext);
}

app.Run();  
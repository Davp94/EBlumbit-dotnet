using System.Text;
using Npgsql;
using EBlumbit.Authorization;
using EBlumbit.Data;
using EBlumbit.exceptions;
using EBlumbit.Repository;
using EBlumbit.Repository.impl;
using EBlumbit.Repository.spec;
using EBlumbit.Seeders;
using EBlumbit.Services;
using EBlumbit.Services.impl;
using EBlumbit.Services.spec;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Serilog;

DotNetEnv.Env.Load();
var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

var connectionString = ResolveConnectionString(builder.Configuration);

builder.Services.AddDbContext<AppDbContext>(options => 
    options.UseNpgsql(connectionString)
);

//Serilog
builder.Host.UseSerilog((context, services, config) => 
    config.ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
);

//repositories
builder.Services.AddScoped<UserRepository>();
builder.Services.AddScoped<SucursalRepository>();
builder.Services.AddScoped<AlmacenRepository>();

builder.Services.AddScoped<PermissionRepository>();
builder.Services.AddScoped<RoleRepository>();
builder.Services.AddScoped<ICategoriaRepository, CategoriaRepository>();
builder.Services.AddScoped<IClienteRepository, ClienteDapperRepository>();
builder.Services.AddScoped<ICompraRepository, CompraRepository>();
builder.Services.AddScoped<IInventarioRepository, InventarioRepository>();
builder.Services.AddScoped<IProductoRepository, ProductoRepository>();
builder.Services.AddScoped<IProveedorRepository, ProveedorDapperRepository>();
builder.Services.AddScoped<IVentaRepository, VentaRepository>();

//Services
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<SucursalService>();
builder.Services.AddScoped<AlmacenService>();
builder.Services.AddScoped<PermissionService>();
builder.Services.AddScoped<RoleService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ICategoriaService, CategoriaService>();
builder.Services.AddScoped<IClienteService, ClienteService>();
builder.Services.AddScoped<IComprasService, ComprasService>();
builder.Services.AddScoped<IFIleService, FileService>();
builder.Services.AddScoped<IProductoService, ProductoService>();
builder.Services.AddScoped<IProveedorService, ProveedorService>();
builder.Services.AddScoped<IVentasService, VentasService>();
//Seeders
builder.Services.AddScoped<PermisosSeeder>();
builder.Services.AddScoped<RolSeeder>();
builder.Services.AddScoped<UsuarioSeeder>();
builder.Services.AddScoped<CategoriaSeeder>();
builder.Services.AddScoped<SucursalSeeder>();
builder.Services.AddScoped<AlmacenSeeder>();
builder.Services.AddScoped<ProductoSeeder>();
builder.Services.AddScoped<InventarioSeeder>();
builder.Services.AddScoped<ClienteSeeder>();
builder.Services.AddScoped<ProveedorSeeder>();
builder.Services.AddScoped<DataSeeder>();
builder.Services.AddSwaggerGen();

//Auth JWT
builder.Services.AddAuthentication(options =>
{
   options.DefaultAuthenticateScheme =  JwtBearerDefaults.AuthenticationScheme;
   options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    }).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateAudience = true,
        ValidateIssuer = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(builder.Configuration["Jwt:key"]))
    };

    // Respuestas 401/403 con el mismo envelope ProblemDetails que el resto de errores.
    options.Events = new JwtBearerEvents
    {
        OnChallenge = async context =>
        {
            context.HandleResponse();
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/problem+json";
            var problem = new ProblemDetails
            {
                Status = 401,
                Title = "AUTHENTICATION_EXCEPTION",
                Detail = "No autorizado",
                Instance = context.Request.Path
            };
            problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
            await context.Response.WriteAsJsonAsync(problem);
        },
        OnForbidden = async context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "application/problem+json";
            var problem = new ProblemDetails
            {
                Status = 403,
                Title = "FORBIDDEN",
                Detail = "Acceso denegado",
                Instance = context.Request.Path
            };
            problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
            await context.Response.WriteAsJsonAsync(problem);
        }
    };
});
builder.Services.AddSingleton<IAuthorizationHandler, PermissionHandler>();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("leer:users", policy => policy.Requirements.Add(new PermissionRequirement("leer:users")));
    options.AddPolicy("crear:users", policy => policy.Requirements.Add(new PermissionRequirement("crear:users")));
    options.AddPolicy("actualizar:users", policy => policy.Requirements.Add(new PermissionRequirement("actualizar:users")));
    options.AddPolicy("eliminar:users", policy => policy.Requirements.Add(new PermissionRequirement("eliminar:users")));
    options.AddPolicy("admin:ventas", policy => policy.Requirements.Add(new PermissionRequirement("admin:ventas")));
    options.AddPolicy("leer:compras", policy => policy.Requirements.Add(new PermissionRequirement("leer:compras")));
});

builder.Services.AddControllers();
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    // Mismo envelope que el resto de errores (ProblemDetails) para fallos de validacion.
    options.InvalidModelStateResponseFactory = context =>
    {
        var messages = context.ModelState
            .Where(entry => entry.Value != null && entry.Value.Errors.Count > 0)
            .SelectMany(entry => entry.Value!.Errors.Select(error => new
            {
                Field = ToCamelCase(entry.Key),
                Message = string.IsNullOrWhiteSpace(error.ErrorMessage)
                    ? "Valor invalido"
                    : error.ErrorMessage
            }))
            .Select(item => string.IsNullOrEmpty(item.Field) ? item.Message : $"{item.Field}: {item.Message}")
            .OrderBy(message => message, StringComparer.Ordinal)
            .ToList();

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Error de validacion",
            Detail = string.Join("; ", messages),
            Instance = context.HttpContext.Request.Path
        };
        problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
        return new BadRequestObjectResult(problem);
    };
});
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

var allowedOrigins = (builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .Where(origin => !string.IsNullOrWhiteSpace(origin))
    .ToArray();
builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        if (allowedOrigins.Length == 0)
        {
            policy.AllowAnyOrigin();
        }
        else
        {
            policy.WithOrigins(allowedOrigins);
        }
        policy.AllowAnyHeader().AllowAnyMethod();
    });
});
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Apply pending EF Core migrations before seeding. On a fresh database (for example a
// new Render Postgres instance) the seeders fail if the schema does not exist yet.
// The retry loop tolerates a database that is still starting up.
var startupLogger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
await ApplyMigrationsAsync(app.Services, startupLogger);

using (var scope = app.Services.CreateScope())
{
    var dataSeeder = scope.ServiceProvider.GetRequiredService<DataSeeder>();
    await dataSeeder.SeedAsync();
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseExceptionHandler();

// Liveness/readiness probe used by hosting platforms (Render health checks).
app.MapGet("/health", async (AppDbContext db) =>
{
    try
    {
        return await db.Database.CanConnectAsync()
            ? Results.Ok(new { status = "healthy" })
            : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
    catch
    {
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
});

app.UseSwagger();

app.UseSwaggerUI();

app.UseHttpsRedirection();

app.UseCors("Frontend");

app.UseAuthentication();

app.UseAuthorization();

app.MapControllers();

app.Run();

static string ToCamelCase(string value)
{
    if (string.IsNullOrEmpty(value))
    {
        return value;
    }
    return char.ToLowerInvariant(value[0]) + value[1..];
}

// Reads the configured connection string, falling back to DATABASE_URL (a common
// convention on hosting platforms such as Render) and normalizing postgres:// URIs
// into the keyword=value format Npgsql expects.
static string ResolveConnectionString(IConfiguration configuration)
{
    // DATABASE_URL takes precedence when present; otherwise use the merged
    // configuration value (appsettings.json, then ConnectionStrings__* env vars).
    var connectionString = Environment.GetEnvironmentVariable("DATABASE_URL");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        connectionString = configuration.GetConnectionString("DefaultConnection");
    }
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException(
            "No database connection configured. Set ConnectionStrings__DefaultConnection or DATABASE_URL.");
    }
    return NormalizePostgresConnectionString(connectionString);
}

static string NormalizePostgresConnectionString(string connectionString)
{
    if (!connectionString.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
        && !connectionString.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
    {
        return connectionString;
    }

    var uri = new Uri(connectionString);
    var credentials = uri.UserInfo.Split(':', 2);
    var builder = new NpgsqlConnectionStringBuilder
    {
        Host = uri.Host,
        Port = uri.Port > 0 ? uri.Port : 5432,
        Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
        Username = Uri.UnescapeDataString(credentials[0]),
        Password = credentials.Length > 1 ? Uri.UnescapeDataString(credentials[1]) : string.Empty,
        // Render's internal Postgres endpoint uses self-signed certificates.
        TrustServerCertificate = true
    };
    return builder.ConnectionString;
}

static async Task ApplyMigrationsAsync(IServiceProvider services, Microsoft.Extensions.Logging.ILogger logger)
{
    const int maxAttempts = 10;
    for (var attempt = 1; attempt <= maxAttempts; attempt++)
    {
        try
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.MigrateAsync();
            logger.LogInformation("Database migrations applied successfully.");
            return;
        }
        catch (Exception ex) when (attempt < maxAttempts)
        {
            logger.LogWarning(ex,
                "Database migration attempt {Attempt}/{MaxAttempts} failed. Retrying in 5 seconds...",
                attempt, maxAttempts);
            await Task.Delay(TimeSpan.FromSeconds(5));
        }
    }
}

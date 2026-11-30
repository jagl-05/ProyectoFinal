using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using NorthwindProy.ModelosGenerados;
using NorthwindProy.Services;

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;

// ---------- Base de datos (cadena en secretos de usuario / variables de entorno) ----------
var cs = cfg.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Falta ConnectionStrings:Default");
builder.Services.AddDbContext<NorthwindContext>(o =>
    o.UseMySql(cs, new MySqlServerVersion(new Version(8, 4, 11))));

// ---------- JWT ----------
var jwtKey = cfg["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32)
    throw new InvalidOperationException("Configura Jwt:Key (mínimo 32 caracteres) con user-secrets o variable de entorno Jwt__Key.");

builder.Services.AddSingleton<TokenService>();
builder.Services.AddHttpClient<TurnstileService>(client => client.Timeout = TimeSpan.FromSeconds(5));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = cfg["Jwt:Issuer"],
        ValidateAudience = true,
        ValidAudience = cfg["Jwt:Audience"],
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        ValidateLifetime = true,
        ClockSkew = TimeSpan.FromMinutes(1),
        RoleClaimType = "role",
        NameClaimType = "sub"
    };
    o.Events = new JwtBearerEvents
    {
        // La baja lógica surte efecto de inmediato aunque el token siga vigente.
        OnTokenValidated = async ctx =>
        {
            var db = ctx.HttpContext.RequestServices.GetRequiredService<NorthwindContext>();
            if (!int.TryParse(ctx.Principal?.FindFirstValue("sub"), out var uid)) { ctx.Fail("Token inválido."); return; }
            if (!await db.Users.AsNoTracking().AnyAsync(u => u.UserId == uid && u.IsActive == true)) ctx.Fail("Usuario inactivo.");
        },
        OnChallenge = ctx =>
        {
            ctx.HandleResponse();
            ctx.Response.StatusCode = 401;
            return ctx.Response.WriteAsJsonAsync(new { message = "Debes iniciar sesión para continuar." });
        },
        OnForbidden = ctx =>
        {
            ctx.Response.StatusCode = 403;
            return ctx.Response.WriteAsJsonAsync(new { message = "No tienes permiso para realizar esta acción." });
        }
    };
});
builder.Services.AddAuthorization();

// ---------- CORS (solo el origen de tu frontend) ----------
var origins = cfg.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod()));

// ---------- Límite de peticiones en login/registro ----------
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = async (ctx, ct) =>
        await ctx.HttpContext.Response.WriteAsJsonAsync(new { message = "Demasiadas solicitudes. Espera un momento e intenta de nuevo." }, ct);
    o.AddPolicy("auth", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "anon",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddControllers().ConfigureApiBehaviorOptions(o =>
{
    o.InvalidModelStateResponseFactory = ctx => new BadRequestObjectResult(new
    {
        message = "Hay datos inválidos en la solicitud.",
        errors = ctx.ModelState.Where(e => e.Value!.Errors.Count > 0)
            .ToDictionary(e => e.Key, e => e.Value!.Errors.Select(x => x.ErrorMessage).ToArray())
    });
});

// ---------- Swagger con botón Authorize (JWT) ----------
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new OpenApiInfo { Title = "Northwind API", Version = "v1" });
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Pega solo el token que devuelve /api/auth/login."
    });
    o.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

var app = builder.Build();

// ---------- Pipeline ----------
// En Azure App Service define la variable ASPNETCORE_FORWARDEDHEADERS_ENABLED=true
// para que se respeten la IP real y el esquema https detrás del proxy.
app.UseExceptionHandler(a => a.Run(async ctx =>
{
    ctx.Response.StatusCode = 500;   // nunca se expone el detalle del error
    await ctx.Response.WriteAsJsonAsync(new { message = "Ocurrió un error inesperado. Intenta más tarde." });
}));
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.UseHttpsRedirection();

// Anti-clickjacking y cabeceras de seguridad
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Frame-Options"] = "DENY";
    // La interfaz de Swagger necesita una CSP menos estricta; el resto de la API conserva la estricta.
    h["Content-Security-Policy"] = ctx.Request.Path.StartsWithSegments("/swagger")
        ? "default-src 'self'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; script-src 'self' 'unsafe-inline'; frame-ancestors 'none'"
        : "default-src 'none'; frame-ancestors 'none'";
    h["X-Content-Type-Options"] = "nosniff";
    h["Referrer-Policy"] = "no-referrer";
    h["Cache-Control"] = "no-store";
    await next();
});

// Swagger: siempre en desarrollo; en Azure solo si Swagger__Enabled=true
if (app.Environment.IsDevelopment() || cfg.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

// ---------- Semilla: roles + primer administrador (solo si no existe ninguno) ----------
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<NorthwindContext>();
    foreach (var name in new[] { "Admin", "Employee", "Customer" })
        if (!await db.Roles.AnyAsync(r => r.Name == name)) db.Roles.Add(new Role { Name = name });
    await db.SaveChangesAsync();

    var email = cfg["Seed:AdminEmail"]?.Trim().ToLowerInvariant();
    var pwd = cfg["Seed:AdminPassword"];
    if (!string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(pwd)
        && !await db.Users.AnyAsync(u => u.Role.Name == "Admin"))
    {
        var err = PasswordPolicy.Validate(pwd);
        if (err is not null) throw new InvalidOperationException("Seed:AdminPassword inválida. " + err);
        var emp = new Employee { FirstName = "Admin", LastName = "Sistema", Title = "Administrador", HireDate = DateTime.UtcNow.Date, Notes = "" };
        db.Employees.Add(emp);
        await db.SaveChangesAsync();
        var roleId = await db.Roles.Where(r => r.Name == "Admin").Select(r => r.RoleId).FirstAsync();
        db.Users.Add(new User { Email = email, PasswordHash = BCrypt.Net.BCrypt.HashPassword(pwd), RoleId = roleId, EmployeeId = emp.EmployeeId, IsActive = true });
        await db.SaveChangesAsync();
    }
}

app.Run();
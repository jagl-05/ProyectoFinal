using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using NorthwindProy.Dtos;
using NorthwindProy.ModelosGenerados;
using NorthwindProy.Services;

namespace NorthwindProy.Controllers;

[ApiController]
[Route("api/auth")]
[EnableRateLimiting("auth")]
public class AuthController(NorthwindContext db, TokenService tokens, TurnstileService turnstile) : ControllerBase
{
    private const int MaxAttempts = 3;
    private static readonly TimeSpan LockTime = TimeSpan.FromMinutes(15);
    private static readonly string DummyHash = BCrypt.Net.BCrypt.HashPassword("dummy-password-for-timing");

    /// <summary>Registro autónomo de clientes. El rol SIEMPRE es Customer.</summary>
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterCustomerDto dto)
    {
        var email = dto.Email.Trim().ToLowerInvariant();
        var pwdError = PasswordPolicy.Validate(dto.Password);
        if (pwdError is not null) return BadRequest(Api.Msg(pwdError));

        var company = Sanitizer.Clean(dto.CompanyName);
        if (company is null) return BadRequest(Api.Msg("El nombre del cliente/empresa es obligatorio."));

        if (await db.Users.AnyAsync(u => u.Email == email))
            return Conflict(Api.Msg("Ya existe una cuenta con ese correo."));

        var roleId = await db.Roles.Where(r => r.Name == "Customer").Select(r => r.RoleId).FirstAsync();

        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            var customer = new Customer
            {
                CustomerId = await NewCustomerId(),
                CompanyName = company,
                ContactName = Sanitizer.Clean(dto.ContactName),
                Address = Sanitizer.Clean(dto.Address),
                City = Sanitizer.Clean(dto.City),
                Region = Sanitizer.Clean(dto.Region),
                PostalCode = Sanitizer.Clean(dto.PostalCode),
                Country = Sanitizer.Clean(dto.Country),
                Phone = Sanitizer.Clean(dto.Phone),
                IsActive = true
            };
            db.Customers.Add(customer);
            db.Users.Add(new User
            {
                Email = email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password),
                RoleId = roleId,
                CustomerId = customer.CustomerId,
                IsActive = true
            });
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateException)
        {
            return Conflict(Api.Msg("No se pudo completar el registro. Verifica que el correo no esté registrado."));
        }
        return StatusCode(201, Api.Msg("Registro exitoso. Ya puedes iniciar sesión."));
    }

    /// <summary>Login con bloqueo tras 3 intentos fallidos.</summary>
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginDto dto)
    {
        var captchaResult = await turnstile.ValidateAsync(
            dto.TurnstileToken,
            HttpContext.Connection.RemoteIpAddress?.ToString(),
            HttpContext.RequestAborted);
        if (captchaResult == TurnstileValidationResult.Unavailable)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, Api.Msg("No se pudo validar la verificación. Intenta de nuevo."));
        if (captchaResult != TurnstileValidationResult.Valid)
            return BadRequest(Api.Msg("Completa la verificación CAPTCHA para continuar."));

        var email = dto.Email.Trim().ToLowerInvariant();
        var now = DateTime.UtcNow;
        var user = await db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.Email == email);

        if (user is null)
        {
            BCrypt.Net.BCrypt.Verify(dto.Password, DummyHash);   // iguala tiempos de respuesta
            return Unauthorized(Api.Msg("Correo o contraseña incorrectos."));
        }

        if (user.LockoutUntil > now)
        {
            var mins = (int)Math.Ceiling((user.LockoutUntil!.Value - now).TotalMinutes);
            return StatusCode(423, Api.Msg($"Cuenta bloqueada temporalmente por intentos fallidos. Intenta de nuevo en {mins} minuto(s)."));
        }

        if (!BCrypt.Net.BCrypt.Verify(dto.Password, user.PasswordHash))
        {
            user.FailedAttempts++;
            if (user.FailedAttempts >= MaxAttempts)
            {
                user.LockoutUntil = now.Add(LockTime);
                user.FailedAttempts = 0;
                await db.SaveChangesAsync();
                return StatusCode(423, Api.Msg($"Superaste {MaxAttempts} intentos. Cuenta bloqueada {LockTime.TotalMinutes:0} minutos."));
            }
            await db.SaveChangesAsync();
            return Unauthorized(Api.Msg($"Correo o contraseña incorrectos. Intentos restantes: {MaxAttempts - user.FailedAttempts}."));
        }

        var active = user.IsActive == true;
        if (active && user.CustomerId is not null)
            active = await db.Customers.AnyAsync(c => c.CustomerId == user.CustomerId && c.IsActive == true);
        if (!active) return Unauthorized(Api.Msg("Correo o contraseña incorrectos."));

        user.FailedAttempts = 0;
        user.LockoutUntil = null;
        await db.SaveChangesAsync();

        var (token, expires) = tokens.Create(user);
        return Ok(new AuthResponse(token, expires, user.Role.Name));
    }

    private async Task<string> NewCustomerId()
    {
        for (var i = 0; i < 10; i++)
        {
            var id = RandomNumberGenerator.GetString("ABCDEFGHIJKLMNOPQRSTUVWXYZ", 5);
            if (!await db.Customers.AnyAsync(c => c.CustomerId == id)) return id;
        }
        throw new InvalidOperationException("No se pudo generar un identificador de cliente.");
    }
}

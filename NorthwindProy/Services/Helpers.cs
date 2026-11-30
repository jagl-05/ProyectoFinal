using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NorthwindProy.ModelosGenerados;

namespace NorthwindProy.Services;

public static class Api
{
    public static object Msg(string message) => new { message };
}

/// <summary>Sanitización de entradas (anti-XSS): quita etiquetas HTML, comillas dobles y caracteres de control.</summary>
public static class Sanitizer
{
    private static readonly Regex Tags = new("<[^>]*>", RegexOptions.Compiled);
    private static readonly Regex Control = new(@"\p{C}", RegexOptions.Compiled);

    public static string? Clean(string? input)
    {
        if (input is null) return null;
        var s = Tags.Replace(input, "");
		s = s.Replace("<", "").Replace(">", "").Replace("\"", "").Replace("'", "").Replace("`", "");
		s = Control.Replace(s, "").Trim();
        return s.Length == 0 ? null : s;
    }
}

public static class PasswordPolicy
{
    public static string? Validate(string p)
    {
        if (p.Length < 8 || p.Length > 72) return "La contraseña debe tener entre 8 y 72 caracteres.";
        if (!p.Any(char.IsUpper) || !p.Any(char.IsLower) || !p.Any(char.IsDigit))
            return "La contraseña debe incluir mayúscula, minúscula y número.";
        return null;
    }
}

public class TokenService(IConfiguration cfg)
{
    public (string Token, DateTime Expires) Create(User u)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(cfg["Jwt:Key"]!));
        var expires = DateTime.UtcNow.AddMinutes(int.Parse(cfg["Jwt:ExpireMinutes"] ?? "30"));
        var claims = new List<Claim>
        {
            new("sub", u.UserId.ToString()),
            new("email", u.Email),
            new("role", u.Role.Name)
        };
        if (u.CustomerId is not null) claims.Add(new Claim("customerId", u.CustomerId));
        if (u.EmployeeId is not null) claims.Add(new Claim("employeeId", u.EmployeeId.Value.ToString()));

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = cfg["Jwt:Issuer"],
            Audience = cfg["Jwt:Audience"],
            Subject = new ClaimsIdentity(claims),
            Expires = expires,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        });
        return (token, expires);
    }
}

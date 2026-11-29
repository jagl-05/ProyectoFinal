using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NorthwindProy.Dtos;
using NorthwindProy.ModelosGenerados;
using NorthwindProy.Services;

namespace NorthwindProy.Controllers;

[ApiController]
[Route("api/employees")]
[Authorize(Roles = "Admin")]
public class EmployeesController(NorthwindContext db) : ControllerBase
{
    /// <summary>Solo el administrador da de alta empleados/administradores (Employees + Users).</summary>
    [HttpPost]
    public async Task<IActionResult> Create(CreateEmployeeDto dto)
    {
        if (dto.Role is not ("Employee" or "Admin"))
            return BadRequest(Api.Msg("El rol debe ser 'Employee' o 'Admin'."));
        var pwdError = PasswordPolicy.Validate(dto.Password);
        if (pwdError is not null) return BadRequest(Api.Msg(pwdError));

        var email = dto.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email))
            return Conflict(Api.Msg("Ya existe un usuario con ese correo."));

        var first = Sanitizer.Clean(dto.FirstName);
        var last = Sanitizer.Clean(dto.LastName);
        if (first is null || last is null) return BadRequest(Api.Msg("Nombre y apellido son obligatorios."));

        var roleId = await db.Roles.Where(r => r.Name == dto.Role).Select(r => r.RoleId).FirstAsync();

        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            var emp = new Employee
            {
                FirstName = first, LastName = last, Title = Sanitizer.Clean(dto.Title),
                HireDate = DateTime.UtcNow.Date, Notes = ""
            };
            db.Employees.Add(emp);
            await db.SaveChangesAsync();   // genera EmployeeId

            db.Users.Add(new User
            {
                Email = email, PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password),
                RoleId = roleId, EmployeeId = emp.EmployeeId, IsActive = true
            });
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return StatusCode(201, new { message = "Empleado registrado correctamente.", id = emp.EmployeeId });
        }
        catch (DbUpdateException)
        {
            return Conflict(Api.Msg("No se pudo registrar al empleado (posible duplicado)."));
        }
    }

    /// <summary>Solo viajan id, nombre y puesto. Salary, Photo, Notes, etc. nunca salen.</summary>
    [HttpGet]
    public async Task<ActionResult<List<EmployeeDto>>> List() =>
        await db.Employees.AsNoTracking().OrderBy(e => e.LastName)
            .Select(e => new EmployeeDto(e.EmployeeId, e.FirstName, e.LastName, e.Title)).ToListAsync();
}

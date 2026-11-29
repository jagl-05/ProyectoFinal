using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NorthwindProy.Dtos;
using NorthwindProy.ModelosGenerados;
using NorthwindProy.Services;

namespace NorthwindProy.Controllers;

[ApiController]
[Route("api/customers")]
[Authorize]
public class CustomersController(NorthwindContext db) : ControllerBase
{
    [HttpGet]
    [Authorize(Roles = "Admin,Employee")]
    public async Task<ActionResult<List<CustomerDto>>> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] bool includeInactive = false)
    {
        page = Math.Max(page, 1); pageSize = Math.Clamp(pageSize, 1, 50);
        var q = db.Customers.AsNoTracking().AsQueryable();
        if (!(includeInactive && User.IsInRole("Admin"))) q = q.Where(c => c.IsActive == true);
        return await q.OrderBy(c => c.CompanyName).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(c => new CustomerDto(c.CustomerId, c.CompanyName, c.ContactName, c.City, c.Country, c.Phone, c.IsActive == true))
            .ToListAsync();
    }

    [HttpGet("me")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> Me()
    {
        var id = User.FindFirstValue("customerId");
        var c = await db.Customers.AsNoTracking().Where(x => x.CustomerId == id)
            .Select(x => new CustomerDto(x.CustomerId, x.CompanyName, x.ContactName, x.City, x.Country, x.Phone, x.IsActive == true))
            .FirstOrDefaultAsync();
        return c is null ? NotFound(Api.Msg("Cliente no encontrado.")) : Ok(c);
    }

    /// <summary>BAJA LÓGICA: nunca se borra la fila.</summary>
    [HttpDelete("{id}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Deactivate(string id)
    {
        var c = await db.Customers.FindAsync(id);
        if (c is null) return NotFound(Api.Msg("Cliente no encontrado."));
        if (c.IsActive != true) return Conflict(Api.Msg("El cliente ya estaba dado de baja."));

        // Regla de negocio: no dar de baja con pedidos pendientes de envío.
        if (await db.Orders.AnyAsync(o => o.CustomerId == id && o.ShippedDate == null))
            return Conflict(Api.Msg("No se puede dar de baja: el cliente tiene pedidos pendientes de envío."));

        c.IsActive = false;
        await db.SaveChangesAsync();
        await db.Users.Where(u => u.CustomerId == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, (bool?)false));
        return Ok(Api.Msg("Cliente dado de baja correctamente."));
    }

    [HttpPost("{id}/reactivate")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Reactivate(string id)
    {
        var c = await db.Customers.FindAsync(id);
        if (c is null) return NotFound(Api.Msg("Cliente no encontrado."));
        c.IsActive = true;
        await db.SaveChangesAsync();
        await db.Users.Where(u => u.CustomerId == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, (bool?)true));
        return Ok(Api.Msg("Cliente reactivado correctamente."));
    }
}

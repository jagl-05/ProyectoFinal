using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NorthwindProy.Dtos;
using NorthwindProy.ModelosGenerados;

namespace NorthwindProy.Controllers;

[ApiController]
[Route("api/shippers")]
[Authorize]
public class ShippersController(NorthwindContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<ShipperDto>>> List() =>
        await db.Shippers.AsNoTracking().OrderBy(s => s.CompanyName)
            .Select(s => new ShipperDto(s.ShipperId, s.CompanyName)).ToListAsync();
}

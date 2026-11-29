using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NorthwindProy.Dtos;
using NorthwindProy.ModelosGenerados;
using NorthwindProy.Services;

namespace NorthwindProy.Controllers;

[ApiController]
[Route("api/products")]
public class ProductsController(NorthwindContext db) : ControllerBase
{
    /// <summary>Catálogo público: sin descontinuados y sin datos internos (stock exacto, proveedor, etc.).</summary>
    [HttpGet]
    public async Task<ActionResult<List<ProductDto>>> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        page = Math.Max(page, 1); pageSize = Math.Clamp(pageSize, 1, 50);
        return await db.Products.AsNoTracking().Where(p => p.Discontinued == 0)
            .OrderBy(p => p.ProductName).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(p => new ProductDto(p.ProductId, p.ProductName, p.QuantityPerUnit, p.UnitPrice ?? 0, (p.UnitsInStock ?? 0) > 0))
            .ToListAsync();
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var p = await db.Products.AsNoTracking().Where(x => x.ProductId == id && x.Discontinued == 0)
            .Select(x => new ProductDto(x.ProductId, x.ProductName, x.QuantityPerUnit, x.UnitPrice ?? 0, (x.UnitsInStock ?? 0) > 0))
            .FirstOrDefaultAsync();
        return p is null ? NotFound(Api.Msg("Producto no disponible.")) : Ok(p);
    }
}

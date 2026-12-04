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
            .Select(p => new ProductDto(p.ProductId, p.ProductName, p.QuantityPerUnit, p.UnitPrice ?? 0, (p.UnitsInStock ?? 0) > 0, p.UnitsInStock))
            .ToListAsync();
    }

    /// <summary>Catálogo público con filtro por nombre, categoría o proveedor, paginado.</summary>
    [HttpGet("filtrar")]
    public async Task<IActionResult> Filtrar([FromQuery] string? q, [FromQuery] int p = 1)
    {
        const int pageSize = 12;
        p = Math.Max(p, 1);

        var query = db.Products.AsNoTracking().Where(prod => prod.Discontinued == 0);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(prod =>
                prod.ProductName.Contains(term) ||
                (prod.Category != null && prod.Category.CategoryName.Contains(term)) ||
                (prod.Supplier != null && prod.Supplier.CompanyName.Contains(term)));
        }

        var total = await query.CountAsync();
        var totalPages = (int)Math.Ceiling(total / (double)pageSize);
        var items = await query
            .OrderBy(prod => prod.ProductName)
            .Skip((p - 1) * pageSize).Take(pageSize)
            .Select(prod => new ProductFilterDto(
                prod.ProductId,
                prod.ProductName,
                prod.Category != null ? prod.Category.CategoryName : null,
                prod.Supplier != null ? prod.Supplier.CompanyName : null,
                prod.UnitPrice ?? 0,
                prod.UnitsInStock))
            .ToListAsync();

        return Ok(new { items, total, page = p, totalPages, hasMore = p < totalPages });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var p = await db.Products.AsNoTracking().Where(x => x.ProductId == id && x.Discontinued == 0)
            .Select(x => new ProductDto(x.ProductId, x.ProductName, x.QuantityPerUnit, x.UnitPrice ?? 0, (x.UnitsInStock ?? 0) > 0, x.UnitsInStock))
            .FirstOrDefaultAsync();
        return p is null ? NotFound(Api.Msg("Producto no disponible.")) : Ok(p);
    }
}

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NorthwindProy.Dtos;
using NorthwindProy.ModelosGenerados;
using NorthwindProy.Services;

namespace NorthwindProy.Controllers;

[ApiController]
[Route("api/orders")]
[Authorize]
public class OrdersController(NorthwindContext db) : ControllerBase
{
    /// <summary>Registro de venta. Precio, descuento, fecha y cliente los decide el SERVIDOR.</summary>
    [HttpPost]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> Create(CreateOrderDto dto)
    {
        var customerId = User.FindFirstValue("customerId");          // del token, no del body
        var customer = customerId is null ? null : await db.Customers.FindAsync(customerId);
        if (customer is null || customer.IsActive != true)
            return StatusCode(403, Api.Msg("Tu cuenta no puede realizar compras."));

        // Duplicados dentro del pedido
        if (dto.Items.GroupBy(i => i.ProductId).Any(g => g.Count() > 1))
            return Conflict(Api.Msg("No repitas el mismo producto en el pedido; ajusta la cantidad."));

        if (!await db.Shippers.AnyAsync(s => s.ShipperId == dto.ShipVia))
            return BadRequest(Api.Msg("La paquetería seleccionada no existe."));

        var ids = dto.Items.Select(i => i.ProductId).ToList();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.ProductId))
            .ToDictionaryAsync(p => p.ProductId);

        foreach (var item in dto.Items)
        {
            if (!products.TryGetValue(item.ProductId, out var p))
                return NotFound(Api.Msg($"El producto {item.ProductId} no existe."));
            if (p.Discontinued != 0)
                return Conflict(Api.Msg($"El producto '{p.ProductName}' está descontinuado y no puede comprarse."));
            if ((p.UnitsInStock ?? 0) < item.Quantity)
                return Conflict(Api.Msg($"Stock insuficiente para '{p.ProductName}'."));
        }

        var now = DateTime.UtcNow;
        var order = new Order
        {
            CustomerId = customerId, OrderDate = now, RequiredDate = now.AddDays(7),
            ShipVia = dto.ShipVia, Freight = 0,
            ShipName = Sanitizer.Clean(dto.ShipName) ?? customer.CompanyName,
            ShipAddress = Sanitizer.Clean(dto.ShipAddress) ?? customer.Address,
            ShipCity = Sanitizer.Clean(dto.ShipCity) ?? customer.City,
            ShipRegion = Sanitizer.Clean(dto.ShipRegion) ?? customer.Region,
            ShipPostalCode = Sanitizer.Clean(dto.ShipPostalCode) ?? customer.PostalCode,
            ShipCountry = Sanitizer.Clean(dto.ShipCountry) ?? customer.Country
        };

        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var item in dto.Items)
        {
            var qty = item.Quantity;
            var pid = item.ProductId;
            // Descuento atómico de stock: falla si otro comprador se llevó el inventario mientras tanto.
            var affected = await db.Products
                .Where(p => p.ProductId == pid && p.Discontinued == 0 && p.UnitsInStock >= qty)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.UnitsInStock, p => (short?)(p.UnitsInStock - qty)));
            if (affected == 0)
            {
                await tx.RollbackAsync();
                return Conflict(Api.Msg($"El producto '{products[pid].ProductName}' ya no tiene stock suficiente."));
            }
            order.OrderDetails.Add(new OrderDetail
            {
                ProductId = pid,
                UnitPrice = products[pid].UnitPrice ?? 0,   // precio de la BD, jamás del navegador
                Quantity = (short)qty,
                Discount = 0m                               // regla de descuentos: solo del servidor
            });
        }
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        return CreatedAtAction(nameof(GetById), new { id = order.OrderId }, ToDto(order));
    }

    [HttpGet("mine")]
    [Authorize(Roles = "Customer")]
    public async Task<ActionResult<List<OrderDto>>> Mine()
    {
        var customerId = User.FindFirstValue("customerId");
        var orders = await db.Orders.AsNoTracking().Include(o => o.OrderDetails).ThenInclude(d => d.Product)
            .Where(o => o.CustomerId == customerId).OrderByDescending(o => o.OrderDate).Take(100).ToListAsync();
        return orders.Select(ToDto).ToList();
    }

    [HttpGet]
    [Authorize(Roles = "Admin,Employee")]
    public async Task<ActionResult<List<OrderDto>>> All([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        page = Math.Max(page, 1); pageSize = Math.Clamp(pageSize, 1, 50);
        var orders = await db.Orders.AsNoTracking().Include(o => o.OrderDetails).ThenInclude(d => d.Product)
            .OrderByDescending(o => o.OrderId).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return orders.Select(ToDto).ToList();
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id)
    {
        var order = await db.Orders.AsNoTracking().Include(o => o.OrderDetails).ThenInclude(d => d.Product).FirstOrDefaultAsync(o => o.OrderId == id);
        // Un cliente solo ve lo suyo; para lo demás responde 404 (evita enumerar pedidos ajenos).
        if (order is null || (User.IsInRole("Customer") && order.CustomerId != User.FindFirstValue("customerId")))
            return NotFound(Api.Msg("Pedido no encontrado."));
        return Ok(ToDto(order));
    }

    private static OrderDto ToDto(Order o) => new(
        o.OrderId, o.CustomerId, o.OrderDate, o.ShippedDate,
        o.OrderDetails.Sum(d => d.UnitPrice * d.Quantity * (1 - d.Discount)),
        o.OrderDetails.Select(d => new OrderItemOut(d.ProductId,
            d.Product != null ? d.Product.ProductName : ("Producto " + d.ProductId), d.Quantity, d.UnitPrice)).ToList());
}

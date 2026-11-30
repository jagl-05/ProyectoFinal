using System.ComponentModel.DataAnnotations;

namespace NorthwindProy.Dtos;

// ---------- Entrada ----------
public class RegisterCustomerDto
{
    [Required(ErrorMessage = "El correo es obligatorio."), EmailAddress(ErrorMessage = "Correo inválido."), StringLength(100)]
    public string Email { get; set; } = "";
    [Required(ErrorMessage = "La contraseña es obligatoria."), StringLength(72, MinimumLength = 8, ErrorMessage = "La contraseña debe tener entre 8 y 72 caracteres.")]
    public string Password { get; set; } = "";
    [Required(ErrorMessage = "El nombre del cliente/empresa es obligatorio."), StringLength(40)]
    public string CompanyName { get; set; } = "";
    [StringLength(30)] public string? ContactName { get; set; }
    [StringLength(60)] public string? Address { get; set; }
    [StringLength(15)] public string? City { get; set; }
    [StringLength(15)] public string? Region { get; set; }
    [StringLength(10)] public string? PostalCode { get; set; }
    [StringLength(15)] public string? Country { get; set; }
    [StringLength(24)] public string? Phone { get; set; }
}

public class LoginDto
{
    [Required(ErrorMessage = "El correo es obligatorio."), StringLength(100)] public string Email { get; set; } = "";
    [Required(ErrorMessage = "La contraseña es obligatoria."), StringLength(72)] public string Password { get; set; } = "";
    [Required(ErrorMessage = "Completa la verificación CAPTCHA."), StringLength(2048, MinimumLength = 1)] public string TurnstileToken { get; set; } = "";
}

public class CreateEmployeeDto
{
    [Required, EmailAddress, StringLength(100)] public string Email { get; set; } = "";
    [Required, StringLength(72, MinimumLength = 8)] public string Password { get; set; } = "";
    [Required(ErrorMessage = "El nombre es obligatorio."), StringLength(10, ErrorMessage = "El nombre admite máximo 10 caracteres.")]
    public string FirstName { get; set; } = "";
    [Required(ErrorMessage = "El apellido es obligatorio."), StringLength(20)] public string LastName { get; set; } = "";
    [StringLength(30)] public string? Title { get; set; }
    [Required] public string Role { get; set; } = "Employee";   // Employee | Admin
}

public class OrderItemDto
{
    [Range(1, int.MaxValue, ErrorMessage = "Producto inválido.")] public int ProductId { get; set; }
    [Range(1, 100, ErrorMessage = "La cantidad debe estar entre 1 y 100.")] public int Quantity { get; set; }
    // No existe UnitPrice: aunque el navegador lo envíe, se ignora. El precio sale de la BD.
}

public class CreateOrderDto
{
    [Required, MinLength(1, ErrorMessage = "El pedido debe tener al menos un producto."), MaxLength(50)]
    public List<OrderItemDto> Items { get; set; } = new();
    [Range(1, int.MaxValue, ErrorMessage = "Paquetería inválida.")] public int ShipVia { get; set; }
    [StringLength(40)] public string? ShipName { get; set; }
    [StringLength(60)] public string? ShipAddress { get; set; }
    [StringLength(15)] public string? ShipCity { get; set; }
    [StringLength(15)] public string? ShipRegion { get; set; }
    [StringLength(10)] public string? ShipPostalCode { get; set; }
    [StringLength(15)] public string? ShipCountry { get; set; }
}

// ---------- Salida (solo lo necesario; jamás se devuelven las entidades) ----------
public record AuthResponse(string Token, DateTime ExpiresAtUtc, string Role);
public record ProductDto(int Id, string Name, string? QuantityPerUnit, decimal Price, bool InStock);
public record ShipperDto(int Id, string Name);
public record CustomerDto(string Id, string CompanyName, string? ContactName, string? City, string? Country, string? Phone, bool IsActive);
public record EmployeeDto(int Id, string FirstName, string LastName, string? Title);
public record OrderItemOut(int ProductId, string ProductName, int Quantity, decimal UnitPrice);
public record OrderDto(int OrderId, string? CustomerId, DateTime? OrderDate, DateTime? ShippedDate, decimal Total, List<OrderItemOut> Items);
public record ProductFilterDto(int ProductId, string ProductName, string? Category, string? Supplier, decimal UnitPrice, short? UnitsInStock);

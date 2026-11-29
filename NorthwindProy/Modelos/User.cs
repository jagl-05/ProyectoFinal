using System;
using System.Collections.Generic;

namespace NorthwindProy.ModelosGenerados;

public partial class User
{
    public int UserId { get; set; }

    public string Email { get; set; } = null!;

    public string PasswordHash { get; set; } = null!;

    public int RoleId { get; set; }

    public string? CustomerId { get; set; }

    public int? EmployeeId { get; set; }

    public int FailedAttempts { get; set; }

    public DateTime? LockoutUntil { get; set; }

    public bool? IsActive { get; set; }

    public virtual Customer? Customer { get; set; }

    public virtual Employee? Employee { get; set; }

    public virtual Role Role { get; set; } = null!;
}

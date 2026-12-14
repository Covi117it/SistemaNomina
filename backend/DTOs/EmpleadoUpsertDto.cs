using System;
using System.ComponentModel.DataAnnotations;
using backend.Models;

namespace backend.DTOs
{
    public class EmpleadoUpsertDto
    {
        [StringLength(20)]
        public string? Codigo { get; set; }

        [Required(ErrorMessage = "El nombre del empleado es obligatorio.")]
        [StringLength(150)]
        public string Nombres { get; set; } = string.Empty;

        [StringLength(11)]
        public string? TipoDocumento { get; set; }

        [StringLength(20)]
        public string? Cedula { get; set; }

        [RegularExpression("^(ACTIVO|INACTIVO)$", ErrorMessage = "El estatus debe ser ACTIVO o INACTIVO.")]
        public string? EStatus { get; set; } = "ACTIVO";

        [StringLength(100)]
        public string? Puesto { get; set; }

        public DateTime? FechaIngreso { get; set; }
        public DateTime? FechaNacimiento { get; set; }

        [EmailAddress(ErrorMessage = "El correo electrónico no tiene un formato válido.")]
        [StringLength(150)]
        public string? Email { get; set; }

        public Empleado ToEntity() => new()
        {
            Codigo = Codigo?.Trim() ?? string.Empty,
            Nombres = Nombres.Trim(),
            TipoDocumento = TipoDocumento?.Trim(),
            Cedula = Cedula?.Trim(),
            EStatus = string.IsNullOrWhiteSpace(EStatus) ? "ACTIVO" : EStatus.Trim().ToUpperInvariant(),
            Puesto = Puesto?.Trim(),
            FechaIngreso = FechaIngreso,
            FechaNacimiento = FechaNacimiento,
            Email = string.IsNullOrWhiteSpace(Email) ? null : Email.Trim()
        };
    }
}

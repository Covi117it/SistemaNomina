using System;
using System.Collections.Generic;
using System.Linq;
using backend.DTOs;
using backend.Models;

namespace backend.Common
{
    public static class NominaEmpleadoValidator
    {
        public static bool EsNoRegistrado(NominaItemDto item) =>
            !item.EmpleadoExiste ||
            item.EStatusEmpleado == "NO_EXISTE" ||
            (item.NombreEmpleado != null && item.NombreEmpleado.Contains("NO REGISTRADO"));

        public static List<NominaItemDto> ObtenerNoRegistrados(IEnumerable<NominaItemDto> items) =>
            items.Where(EsNoRegistrado).ToList();

        public static int EnriquecerConCatalogo(IEnumerable<NominaItemDto> items, Dictionary<string, Empleado> empleadosMap)
        {
            int codigosNoEncontrados = 0;

            foreach (var item in items)
            {
                if (empleadosMap.TryGetValue(item.CodigoEmpleado, out var emp))
                {
                    item.NombreEmpleado = emp.Nombres;
                    item.PuestoEmpleado = emp.Puesto;
                    item.EStatusEmpleado = emp.EStatus;
                    item.EmailDestinatario = emp.Email;
                    item.EmpleadoExiste = true;
                }
                else
                {
                    item.NombreEmpleado = "⚠️ EMPLEADO NO REGISTRADO";
                    item.PuestoEmpleado = "N/A";
                    item.EStatusEmpleado = "NO_EXISTE";
                    item.EmailDestinatario = null;
                    item.EmpleadoExiste = false;
                    codigosNoEncontrados++;
                }
            }

            return codigosNoEncontrados;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using backend.Models;

namespace backend.Common
{
    public class Permissions
    {
        public const string All = "*";
        public const string UsuariosManage = "usuarios:manage";
        public const string EmpleadosRead = "empleados:read";
        public const string EmpleadosCreate = "empleados:create";
        public const string EmpleadosEdit = "empleados:edit";
        public const string EmpleadosDelete = "empleados:delete";
        public const string NominaRead = "nomina:read";
        public const string NominaProcess = "nomina:process";
        public const string VolantesSend = "volantes:send";
        public const string EventosManage = "eventos:manage";

        public static readonly HashSet<string> ValidPermissions = new(StringComparer.OrdinalIgnoreCase)
        {
            UsuariosManage,
            EmpleadosRead,
            EmpleadosCreate,
            EmpleadosEdit,
            EmpleadosDelete,
            NominaRead,
            NominaProcess,
            VolantesSend,
            EventosManage
        };

        public static readonly Dictionary<string, string[]> DefaultRolePermissions = new(StringComparer.OrdinalIgnoreCase)
        {
          ["Admin"] = new[] { All },
          ["RRHH"] = new[]
        {
            EmpleadosRead,
            EmpleadosCreate,
            EmpleadosEdit,
            EmpleadosDelete,
            NominaRead,
            NominaProcess,
            VolantesSend,
            EventosManage
        },

        ["Contador"] = new[]
        {
          EmpleadosRead,
          NominaRead,
          NominaProcess,
          VolantesSend,
          EventosManage

        },

        ["Auditor"] = new[]
        {
          EmpleadosRead,
          NominaRead,
        },

        ["Operador"] = new[]
        {
          EmpleadosRead,
          EmpleadosCreate,
          EmpleadosEdit,
          NominaRead
        }
        };

        public static string[] ObtenerPermisosPorRol(string? rol)
        {
            if (string.IsNullOrWhiteSpace(rol)) return Array.Empty<string>();

            return DefaultRolePermissions.TryGetValue(rol.Trim(), out var permisos)
                ? permisos
                : Array.Empty<string>();
        }

        public static bool TrySanitizePermisosJson(
            string? permisosJson,
            string rol,
            Usuario? actor,
            out string sanitizedJson,
            out string? error,
            out bool isForbidden)
        {
            sanitizedJson = "[]";
            error = null;
            isForbidden = false;

            if (string.Equals(rol, "Admin", StringComparison.OrdinalIgnoreCase))
            {
                sanitizedJson = JsonSerializer.Serialize(new[] { All });
                return true;
            }

            if (string.IsNullOrWhiteSpace(permisosJson) || permisosJson.Trim() == "[]")
            {
                sanitizedJson = JsonSerializer.Serialize(ObtenerPermisosPorRol(rol));
                return true;
            }

            List<string>? requested;
            try
            {
                requested = JsonSerializer.Deserialize<List<string>>(permisosJson);
            }
            catch (JsonException)
            {
                error = "El formato de permisosJson es inválido.";
                return false;
            }

            if (requested == null)
            {
                sanitizedJson = JsonSerializer.Serialize(ObtenerPermisosPorRol(rol));
                return true;
            }

            bool actorEsAdmin = string.Equals(actor?.Rol, "Admin", StringComparison.OrdinalIgnoreCase);
            var limpios = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var raw in requested)
            {
                var perm = raw?.Trim();
                if (string.IsNullOrWhiteSpace(perm)) continue;

                if (string.Equals(perm, All, StringComparison.OrdinalIgnoreCase))
                {
                    error = "No se permite asignar el permiso global '*' a roles distintos de Admin.";
                    isForbidden = true;
                    return false;
                }

                if (!ValidPermissions.Contains(perm))
                {
                    error = $"El permiso '{perm}' no es válido.";
                    return false;
                }

                if (!actorEsAdmin && !TienePermiso(actor, perm))
                {
                    error = $"No tienes permiso para otorgar '{perm}'.";
                    isForbidden = true;
                    return false;
                }

                limpios.Add(perm);
            }

            sanitizedJson = JsonSerializer.Serialize(limpios.ToArray());
            return true;
        }

        public static bool TienePermiso(Usuario? usuario, string permisoRequerido)
        {
            if (usuario == null || !usuario.Activo) return false;

            if (string.Equals(usuario.Rol, "Admin", StringComparison.OrdinalIgnoreCase)) return true;

            var permisosEfectivos = new HashSet<string>(ObtenerPermisosPorRol(usuario.Rol), StringComparer.OrdinalIgnoreCase);
            
            if (!string.IsNullOrWhiteSpace(usuario.PermisosJson) && usuario.PermisosJson != "[]")
            {
                try
                {
                    var customPerms = JsonSerializer.Deserialize<List<string>>(usuario.PermisosJson);

                    if (customPerms != null)
                    {
                        foreach (var perm in customPerms)
                        {
                            permisosEfectivos.Add(perm);
                        }
                    }
                }

                catch (JsonException)
                {
                    // Manejar error de deserialización si es necesario
                }
            }

            return permisosEfectivos.Contains(All) || permisosEfectivos.Contains(permisoRequerido);
        }
    }
}
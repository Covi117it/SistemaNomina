using System;
using System.Linq;
using backend.Common;
using backend.Data;
using backend.DTOs;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace backend.Endpoints
{
    public static class UsuariosEndpoints
    {
        public static void MapUsuariosEndpoints(this IEndpointRouteBuilder app)
        {
            var userGroup = app.MapGroup("/api/usuarios")
                .WithTags("Gestión de Usuarios")
                .RequirePermission(Permissions.UsuariosManage);

            userGroup.MapGet("/", async (AppDbContext db) =>
            {
                var usuarios = await db.Usuarios
                    .AsNoTracking()
                    .OrderBy(u => u.NombreCompleto)
                    .Select(u => new UsuarioDto(
                        u.Id,
                        u.NombreCompleto,
                        u.Email,
                        u.Rol,
                        u.PermisosJson,
                        u.Activo,
                        u.UltimoAcceso,
                        u.FechaCreacion
                    ))
                    .ToListAsync();
                return Results.Ok(usuarios);
            });

            userGroup.MapGet("/{id:int}", async (int id, AppDbContext db) =>
            {
                var usuario = await db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
                if (usuario == null) return Results.NotFound(new { message = "Usuario no encontrado." });
                return Results.Ok(new UsuarioDto(
                    usuario.Id,
                    usuario.NombreCompleto,
                    usuario.Email,
                    usuario.Rol,
                    usuario.PermisosJson,
                    usuario.Activo,
                    usuario.UltimoAcceso,
                    usuario.FechaCreacion
                ));
            });

            userGroup.MapPost("/", async (CrearUsuarioDto dto, AppDbContext db, HttpContext httpContext) =>
            {
                if (string.IsNullOrWhiteSpace(dto.Rol) || !Permissions.DefaultRolePermissions.ContainsKey(dto.Rol))
                {
                    return Results.BadRequest(new { message = "Selecciona un rol válido. No se guardaron los cambios." });
                }

                var currentUser = httpContext.Items["CurrentUser"] as Usuario;

                if (string.Equals(dto.Rol, "Admin", StringComparison.OrdinalIgnoreCase) && !string.Equals(currentUser?.Rol,
                "Admin", StringComparison.OrdinalIgnoreCase))
                {
                    return Results.Json(new { message = "Solo un administrador puede crear un usuario con rol de Admin" },
                    statusCode: StatusCodes.Status403Forbidden);
                }

                if (!Permissions.TrySanitizePermisosJson(dto.PermisosJson, dto.Rol, currentUser, out var permisosSanitizados,
                out var permError, out var permForbidden
                ))
                {
                    return permForbidden
                        ? Results.Json(new { message = permError }, statusCode: StatusCodes.Status403Forbidden)
                        : Results.BadRequest(new { message = permError });
                }

                var emailNormalizado = dto.Email.Trim().ToLower();

                bool yaExiste = await db.Usuarios.AnyAsync(u => u.Email == emailNormalizado);
                if (yaExiste)
                {
                    return Results.BadRequest(new { message = "Ya existe un usuario registrado con este correo electrónico." });
                }
                var nuevoUsuario = new Usuario
                {
                    NombreCompleto = dto.NombreCompleto.Trim(),
                    Email = emailNormalizado,   
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password, workFactor: 12),
                    Rol = dto.Rol,
                    PermisosJson = permisosSanitizados,
                    Activo = true,
                    FechaCreacion = DateTime.UtcNow,
                    FechaActualizacion = DateTime.UtcNow
                };
                await db.Usuarios.AddAsync(nuevoUsuario);
                await db.SaveChangesAsync();

                var ipCliente = httpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
                if (currentUser != null)
                {
                    await AuditoriaHelper.RegistrarAsync(db, currentUser.Id, "AUTH", "action", $"Creó al usuario {nuevoUsuario.NombreCompleto}", $"Rol: {nuevoUsuario.Rol} • Correo: {nuevoUsuario.Email}", ipCliente);
                }
                await AuditoriaHelper.RegistrarAsync(db, nuevoUsuario.Id, "AUTH", "info", "Cuenta registrada en el sistema", $"Creado por {currentUser?.NombreCompleto ?? "Administrador"} con rol {nuevoUsuario.Rol}", ipCliente);

                return Results.Created($"/api/usuarios/{nuevoUsuario.Id}", new UsuarioDto(
                    nuevoUsuario.Id,
                    nuevoUsuario.NombreCompleto,
                    nuevoUsuario.Email,
                    nuevoUsuario.Rol,
                    nuevoUsuario.PermisosJson,
                    nuevoUsuario.Activo,
                    nuevoUsuario.UltimoAcceso,
                    nuevoUsuario.FechaCreacion
                ));
            });

            userGroup.MapPut("/{id:int}", async (int id, ActualizarUsuarioDto dto, AppDbContext db, IAuthService authService, HttpContext httpContext) =>
            {
                if (string.IsNullOrWhiteSpace(dto.Rol) || !Permissions.DefaultRolePermissions.ContainsKey(dto.Rol))
                {
                    return Results.BadRequest(new { message = "Selecciona un rol válido. No se guardaron los cambios." });
                }

                var usuario = await db.Usuarios.FindAsync(id);
                if (usuario == null) return Results.NotFound(new { message = "Usuario no encontrado." });

                var currentUser = httpContext.Items["CurrentUser"] as Usuario;
                
                if ((string.Equals(dto.Rol, "Admin", StringComparison.OrdinalIgnoreCase) || 
                string.Equals(usuario.Rol, "Admin", StringComparison.OrdinalIgnoreCase)) &&
                    !string.Equals(currentUser?.Rol, "Admin", StringComparison.OrdinalIgnoreCase))
                {
                    return Results.Json(new { message = "Solo un Administrador puede gestionar usuarios con rol Admin." }, statusCode: StatusCodes.Status403Forbidden);
                }

                if (!Permissions.TrySanitizePermisosJson(dto.PermisosJson, dto.Rol, currentUser, out var permisosSanitizados, out var permError, out var permForbidden))
                {
                    return permForbidden
                        ? Results.Json(new { message = permError }, statusCode: StatusCodes.Status403Forbidden)
                        : Results.BadRequest(new { message = permError });
                }

                var emailNormalizado = dto.Email.Trim().ToLower();

                bool emailDuplicado = await db.Usuarios
                    .AnyAsync(u => u.Email == emailNormalizado && u.Id != id);
                if (emailDuplicado)
                {
                    return Results.BadRequest(new { message = "El correo ya está en uso por otro usuario." });
                }
                bool requiereRevocarSesiones = !dto.Activo
                    || !string.Equals(usuario.Rol, dto.Rol, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(usuario.PermisosJson, permisosSanitizados, StringComparison.Ordinal)
                    || !string.IsNullOrWhiteSpace(dto.Password);

                usuario.NombreCompleto = dto.NombreCompleto.Trim();
                usuario.Email = emailNormalizado;
                usuario.Rol = dto.Rol;
                usuario.PermisosJson = permisosSanitizados;
                usuario.Activo = dto.Activo;
                usuario.FechaActualizacion = DateTime.UtcNow;
                if (!string.IsNullOrWhiteSpace(dto.Password))
                {
                    usuario.PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password, workFactor: 12);
                }
                await db.SaveChangesAsync();

                if (requiereRevocarSesiones)
                {
                    await authService.RevocarSesionesUsuarioAsync(usuario.Id);
                }

                var ipClientePut = httpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
                if (currentUser != null)
                {
                    await AuditoriaHelper.RegistrarAsync(db, currentUser.Id, "AUTH", "action", $"Actualizó datos del usuario {usuario.NombreCompleto}", $"Rol: {usuario.Rol} • Activo: {usuario.Activo}", ipClientePut);
                }
                await AuditoriaHelper.RegistrarAsync(db, usuario.Id, "AUTH", "warn", "Perfil de usuario actualizado", $"Modificado por {currentUser?.NombreCompleto ?? "Administrador"}", ipClientePut);

                return Results.Ok(new UsuarioDto(
                    usuario.Id,
                    usuario.NombreCompleto,
                    usuario.Email,
                    usuario.Rol,
                    usuario.PermisosJson,
                    usuario.Activo,
                    usuario.UltimoAcceso,
                    usuario.FechaCreacion
                ));
            });

            userGroup.MapDelete("/{id:int}", async (int id, AppDbContext db, IAuthService authService, HttpContext httpContext) =>
            {
                var currentUser = httpContext.Items["CurrentUser"] as Usuario;
                if (currentUser != null && currentUser.Id == id)
                {
                    return Results.BadRequest(new { message = "No puedes eliminar tu propia cuenta." });
                }

                var usuario = await db.Usuarios.FindAsync(id);
                if (usuario == null) return Results.NotFound(new { message = "Usuario no encontrado." });

                if (string.Equals(usuario.Rol, "Admin", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(currentUser?.Rol, "Admin", StringComparison.OrdinalIgnoreCase))
                    {
                        return Results.Json(
                            new { message = "Solo un Administrador puede eliminar cuentas con rol Admin." },
                            statusCode: StatusCodes.Status403Forbidden);
                    }

                    int totalAdmins = await db.Usuarios.CountAsync(u => u.Rol == "Admin" && u.Activo);
                    if (totalAdmins <= 1)
                    {
                        return Results.BadRequest(new { message = "No se puede eliminar el único Administrador del sistema." });
                    }
                }

                var ipClienteDel = httpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
                if (currentUser != null)
                {
                    await AuditoriaHelper.RegistrarAsync(db, currentUser.Id, "AUTH", "warn", $"Eliminó al usuario #{id} - {usuario.NombreCompleto}", $"Correo: {usuario.Email}", ipClienteDel);
                }

                await authService.RevocarSesionesUsuarioAsync(usuario.Id);
                db.Usuarios.Remove(usuario);
                await db.SaveChangesAsync();
                return Results.Ok(new { message = "Usuario eliminado exitosamente." });
            });

            userGroup.MapGet("/{id:int}/auditoria", async (int id, AppDbContext db) =>
            {
                var usuarioExiste = await db.Usuarios.AnyAsync(u => u.Id == id);
                if (!usuarioExiste)
                {
                    return Results.NotFound(new { message = "Usuario no encontrado." });
                }

                var count = await db.AuditoriasAcciones.CountAsync(a => a.UsuarioId == id);
                if (count == 0)
                {
                    var u = await db.Usuarios.FindAsync(id);
                    if (u != null)
                    {
                        db.AuditoriasAcciones.Add(new AuditoriaAccion
                        {
                            UsuarioId = u.Id,
                            Modulo = "AUTH",
                            Tipo = "info",
                            Tarea = "Registro inicial de cuenta en el sistema",
                            Detalles = $"Rol asignado: {u.Rol} • Correo: {u.Email}",
                            FechaHora = u.FechaCreacion,
                            Dispositivo = "Tauri Desktop"
                        });
                        await db.SaveChangesAsync();
                    }
                }

                var accionesDb = await db.AuditoriasAcciones
                    .Where(a => a.UsuarioId == id)
                    .OrderByDescending(a => a.FechaHora)
                    .Take(100)
                    .ToListAsync();

                var acciones = accionesDb.Select(a => new AuditoriaAccionDto(
                    a.Id,
                    a.UsuarioId,
                    a.FechaHora.ToString("dd MMM yyyy"),
                    a.FechaHora.ToString("hh:mm:ss tt"),
                    a.Modulo,
                    a.Tipo,
                    a.Tarea,
                    a.Detalles,
                    a.DireccionIp,
                    a.Dispositivo,
                    DateTime.SpecifyKind(a.FechaHora, DateTimeKind.Utc)
                )).ToList();

                return Results.Ok(acciones);
            });
        }
    }
}

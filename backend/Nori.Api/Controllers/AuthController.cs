using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Nori.Api.Application;
using Nori.Api.Domain;
using Nori.Api.Infrastructure;

namespace Nori.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly NoriDbContext _db;
    private readonly IJwtTokenService _jwt;

    public AuthController(NoriDbContext db, IJwtTokenService jwt)
    {
        _db = db;
        _jwt = jwt;
    }

    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register([FromBody] RegisterRequest req, CancellationToken ct)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Email == email, ct))
            return Conflict(new { error = "An account with this email already exists." });

        // First registered user becomes SuperAdmin so every Nori instance has a full-access owner.
        var isFirstUser = !await _db.Users.AsNoTracking().AnyAsync(ct);
        var user = new User
        {
            Name = req.Name.Trim(),
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password),
            Role = isFirstUser ? "SuperAdmin" : "User"
        };

        _db.Users.Add(user);
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = user.Id,
            Action = "USER_REGISTERED",
            EntityType = "User",
            EntityId = user.Id.ToString()
        });
        await _db.SaveChangesAsync(ct);

        return Ok(new AuthResponse(_jwt.CreateToken(user), user.Id, user.Name, user.Email, user.Role));
    }

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest req, CancellationToken ct)
    {
        var email = req.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (user == null || !BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash))
            return Unauthorized(new { error = "Invalid email or password." });

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = user.Id,
            Action = "USER_LOGIN",
            EntityType = "User",
            EntityId = user.Id.ToString()
        });
        await _db.SaveChangesAsync(ct);

        return Ok(new AuthResponse(_jwt.CreateToken(user), user.Id, user.Name, user.Email, user.Role));
    }

    [Authorize]
    [HttpGet("me")]
    public ActionResult<object> Me()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        return Ok(new
        {
            userId = id,
            name = User.FindFirstValue(ClaimTypes.Name),
            email = User.FindFirstValue(ClaimTypes.Email),
            role = User.FindFirstValue(ClaimTypes.Role)
        });
    }

    // Only SuperAdmin has authority to list or delete users in Nori.
    [Authorize(Roles = "SuperAdmin")]
    [HttpGet("/api/users")]
    public async Task<ActionResult<object>> ListUsers(CancellationToken ct)
    {
        var users = await _db.Users
            .AsNoTracking()
            .OrderByDescending(u => u.CreatedAt)
            .Select(u => new { u.Id, u.Name, u.Email, u.Role, u.CreatedAt })
            .ToListAsync(ct);
        return Ok(users);
    }

    [Authorize(Roles = "SuperAdmin")]
    [HttpDelete("/api/users/{id:guid}")]
    public async Task<IActionResult> DeleteUser(Guid id, CancellationToken ct)
    {
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        if (string.Equals(actorId, id.ToString(), StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "SuperAdmin cannot delete their own active account." });

        var user = await _db.Users.FindAsync(new object[] { id }, ct);
        if (user == null) return NotFound(new { error = "User not found." });

        _db.Users.Remove(user);
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = Guid.TryParse(actorId, out var parsedActor) ? parsedActor : null,
            Action = "USER_DELETED",
            EntityType = "User",
            EntityId = id.ToString()
        });
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }
}

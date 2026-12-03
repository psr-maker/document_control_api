
using dmc_software.DBContext;
using dmc_software.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Collections.Concurrent;
using System.Security.Claims;
using static dmc_software.Models.Requests;

namespace dmc_software.Controllers
{
    [Route("api/auth")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly AppDbContext _context;
        private static readonly ConcurrentDictionary<string, LoginAttempt> _loginAttempts = new();

        public AuthController(AppDbContext context)
        {
            _context = context;
        }

        // LOGIN


        [HttpPost("login")]
        public async Task<IActionResult> Login(
            [FromBody] LoginRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email) ||
                string.IsNullOrWhiteSpace(request.Password))
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Email and password are required"
                });
            }

            string emailKey = request.Email.Trim().ToLowerInvariant();
            if (_loginAttempts.TryGetValue(emailKey, out var blocked) &&
                blocked.LockedUntil > DateTime.UtcNow)
            {
                return StatusCode(429, new
                {
                    success = false,
                    message = "Too many sign-in attempts. Wait a few minutes and try again."
                });
            }

            // Find user and load Role
            var user = await _context.Users
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u =>
                    u.Email.ToLower() == request.Email.Trim().ToLower());

            if (user == null)
                return FailedLogin(emailKey);

            // Check MT and Admin email with RoleId
            if (request.Email.Trim().Equals(
                "MT@Control12",
                StringComparison.OrdinalIgnoreCase))
            {
                var roleName = user.Role?.RoleName ?? "";
                if (roleName != "MT" && roleName != "MD")
                    return FailedLogin(emailKey);
            }
            else if (request.Email.Trim().Equals(
                "Admin@control12",
                StringComparison.OrdinalIgnoreCase))
            {
                if (user.Role == null ||
                    user.Role.RoleName != "Admin")
                    return FailedLogin(emailKey);
            }

            // Check user status
            if (!user.Status)
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "Your account is inactive"
                });
            }

            bool isPasswordValid;
            try
            {
                isPasswordValid = BCrypt.Net.BCrypt.Verify(
                    request.Password,
                    user.Password);
            }
            catch
            {
                isPasswordValid = false;
            }

            if (!isPasswordValid)
                return FailedLogin(emailKey);

            _loginAttempts.TryRemove(emailKey, out _);

            // Create claims
            var claims = new List<Claim>
    {
        new Claim(ClaimTypes.NameIdentifier, user.UserId.ToString()),
        new Claim(ClaimTypes.Name, user.UName),
        new Claim(ClaimTypes.Email, user.Email),
        new Claim(ClaimTypes.Role, user.Role?.RoleName ?? "")
    };

            var identity = new ClaimsIdentity(
                claims,
                CookieAuthenticationDefaults.AuthenticationScheme
            );

            var principal = new ClaimsPrincipal(identity);

            // Create authentication cookie
            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties
                {
                    IsPersistent = false,
                    AllowRefresh = false
                }
            );

            await AuditLogWriter.Write(_context, user.UserId, user.UName, "Login", user.Email);

            return Ok(new
            {
                success = true,
                message = "Login successful",
                userId = user.UserId,
                name = user.UName,
                email = user.Email,
                roleId = user.RoleId,
                roleName = user.Role?.RoleName
            });
        }


        // LOGOUT
        [HttpPost("logout")]
        public async Task<IActionResult> Logout()
        {
            var raw = User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? User.FindFirstValue("UserId");
            int.TryParse(raw, out int userId);
            var name = User.FindFirstValue(ClaimTypes.Name) ?? "";
            if (userId > 0)
            {
                await AuditLogWriter.Write(
                    _context,
                    userId,
                    name,
                    "Logout",
                    string.IsNullOrWhiteSpace(name) ? "Signed out" : name);
            }

            await HttpContext.SignOutAsync(
                CookieAuthenticationDefaults.AuthenticationScheme
            );

            return Ok(new
            {
                success = true,
                message = "Logout successful"
            });
        }

        private IActionResult FailedLogin(string emailKey)
        {
            _loginAttempts.AddOrUpdate(
                emailKey,
                _ => new LoginAttempt(1, DateTime.MinValue),
                (_, current) =>
                {
                    int count = current.Count + 1;
                    var lockedUntil = count >= 5
                        ? DateTime.UtcNow.AddMinutes(5)
                        : DateTime.MinValue;
                    return new LoginAttempt(lockedUntil == DateTime.MinValue ? count : 0, lockedUntil);
                });

            return Unauthorized(new
            {
                success = false,
                message = "Invalid email or password"
            });
        }

        private readonly record struct LoginAttempt(int Count, DateTime LockedUntil);

        // CHECK LOGGED-IN USER
        [HttpGet("me")]
        public IActionResult GetCurrentUser()
        {
            if (User.Identity?.IsAuthenticated != true)
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "Please login"
                });
            }

            return Ok(new
            {
                success = true,
                userId = User.FindFirst(
                    ClaimTypes.NameIdentifier)?.Value,
                name = User.Identity.Name,
                email = User.FindFirst(
                    ClaimTypes.Email)?.Value,
                role = User.FindFirst(
                    ClaimTypes.Role)?.Value
            });
        }
    }
}

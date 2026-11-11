
using dmc_software.DBContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Security.Claims;
using static dmc_software.Models.Requests;

namespace dmc_software.Controllers
{
    [Route("api/auth")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly AppDbContext _context;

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

            // Find user and load Role
            var user = await _context.Users
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u =>
                    u.Email.ToLower() == request.Email.Trim().ToLower());

            if (user == null)
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "Invalid email or password"
                });
            }

            // Check MT and Admin email with RoleId
            if (request.Email.Trim().Equals(
                "MT@Control12",
                StringComparison.OrdinalIgnoreCase))
            {
                if (user.Role == null ||
                    user.Role.RoleName != "MT")
                {
                    return Unauthorized(new
                    {
                        success = false,
                        message = "Invalid email or password"
                    });
                }
            }
            else if (request.Email.Trim().Equals(
                "Admin@control12",
                StringComparison.OrdinalIgnoreCase))
            {
                if (user.Role == null ||
                    user.Role.RoleName != "Admin")
                {
                    return Unauthorized(new
                    {
                        success = false,
                        message = "Invalid email or password"
                    });
                }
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

            // Verify BCrypt password
            bool isPasswordValid = BCrypt.Net.BCrypt.Verify(
                request.Password,
                user.Password
            );

            if (!isPasswordValid)
            {
                return Unauthorized(new
                {
                    success = false,
                    message = "Invalid email or password"
                });
            }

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
            await HttpContext.SignOutAsync(
                CookieAuthenticationDefaults.AuthenticationScheme
            );

            return Ok(new
            {
                success = true,
                message = "Logout successful"
            });
        }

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

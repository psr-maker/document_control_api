using dmc_software.DBContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace dmc_software.Controllers
{
    public class AdminOnlyAttribute : Attribute, IAsyncAuthorizationFilter
    {
        public bool IncludeManagement { get; set; }

        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            var userIdValue = context.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? context.HttpContext.User.FindFirstValue("UserId");

            if (!int.TryParse(userIdValue, out int userId))
            {
                context.Result = new UnauthorizedObjectResult(new
                {
                    message = "Please login."
                });
                return;
            }

            var database = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
            var roleName = await database.Users
                .AsNoTracking()
                .Where(user => user.UserId == userId)
                .Select(user => user.Role != null ? user.Role.RoleName : "")
                .FirstOrDefaultAsync();

            bool admin = string.Equals(roleName, "Admin", StringComparison.OrdinalIgnoreCase);
            bool management = IncludeManagement &&
                (string.Equals(roleName, "MT", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(roleName, "MD", StringComparison.OrdinalIgnoreCase));
            if (!admin && !management)
            {
                context.Result = new ObjectResult(new
                {
                    message = "Only an administrator can change company records."
                })
                {
                    StatusCode = StatusCodes.Status403Forbidden
                };
            }
        }
    }
}

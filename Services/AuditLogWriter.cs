using System.Security.Claims;
using dmc_software.DBContext;
using Microsoft.EntityFrameworkCore;
using static dmc_software.Models.Tables;

namespace dmc_software.Services
{
    public static class AuditLogWriter
    {
        public static async Task Write(AppDbContext db, ClaimsPrincipal user, string action, string detail)
        {
            var raw = user.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? user.FindFirstValue("UserId");
            int.TryParse(raw, out int userId);
            var actor = user.FindFirstValue(ClaimTypes.Name) ?? "";
            if (userId > 0 && string.IsNullOrWhiteSpace(actor))
            {
                actor = await db.Users.AsNoTracking()
                    .Where(row => row.UserId == userId)
                    .Select(row => row.UName)
                    .FirstOrDefaultAsync() ?? "";
            }
            await Write(db, userId, actor, action, detail);
        }

        public static async Task Write(AppDbContext db, int userId, string actorName, string action, string detail)
        {
            var actor = string.IsNullOrWhiteSpace(actorName) ? "Someone" : actorName.Trim();
            var text = detail.Trim();
            if (text.Length > 500) text = text[..500];
            db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                ActorName = actor,
                Action = action.Trim(),
                Detail = text,
                CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
    }
}

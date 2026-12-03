
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.Cookies;
using dmc_software.DBContext;

var builder = WebApplication.CreateBuilder(args);

// Database connection
var connectionString = builder.Configuration
    .GetConnectionString("DefaultConnection");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseMySql(
        connectionString,
        ServerVersion.AutoDetect(connectionString)
    ));

// Add services
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Cookie Authentication
builder.Services.AddAuthentication(
    CookieAuthenticationDefaults.AuthenticationScheme
)
.AddCookie(options =>
{
    options.Cookie.Name = "DocuCoreAuth";
    options.Cookie.HttpOnly = true;

    // Flutter runs on another localhost port, so the session cookie must
    // be sent on that cross-port request during development.
    options.Cookie.SameSite = SameSiteMode.Lax;
    // The IIS site is plain HTTP (192.168.1.57:8080). A Secure cookie is
    // dropped by the browser, so the next call looks signed out.
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

    // Session cookie (not persistent)
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = false;

    // Return API status codes instead of redirecting to login pages
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = 401;
        return Task.CompletedTask;
    };

    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = 403;
        return Task.CompletedTask;
    };
});

// Authorization
builder.Services.AddAuthorization();


builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy
            .SetIsOriginAllowed(origin =>
            {
                if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
                    return false;

                return uri.Host is "localhost" or "127.0.0.1";
            })
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});
//builder.Services.AddCors(options =>
//{
//    options.AddPolicy("DocuCorePolicy", policy =>
//    {
//        policy
//            .WithOrigins(
//                "http://localhost:8081",
//                "http://192.168.1.57:8081"
//            )
//            .AllowAnyHeader()
//            .AllowAnyMethod()
//            .AllowCredentials();
//    });
//});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRouting();

app.UseCors();
//app.UseCors("DocuCorePolicy");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await EnsureDocumentPsCode(db);
    await EnsureDocumentReviews(db);
    await EnsureMdRoleName(db);
    await EnsureDocumentAccess(db);
    await EnsureDocumentAcknowledgements(db);
    await EnsureAuditLog(db);
}

app.Run();

static async Task EnsureMdRoleName(AppDbContext db)
{
    try
    {
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE `Roles` SET `RoleName` = 'MD' WHERE `RoleName` = 'MT'");
    }
    catch (Exception)
    {
    }
}

static async Task EnsureAuditLog(AppDbContext db)
{
    try
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS `AuditLogs` (
              `AuditId` int NOT NULL AUTO_INCREMENT,
              `UserId` int NOT NULL,
              `ActorName` varchar(120) NOT NULL,
              `Action` varchar(40) NOT NULL,
              `Detail` varchar(500) NOT NULL,
              `CreatedAt` datetime(6) NOT NULL,
              PRIMARY KEY (`AuditId`),
              KEY `IX_AuditLogs_CreatedAt` (`CreatedAt`)
            ) CHARACTER SET utf8mb4
            """);
    }
    catch (Exception ex) when (AlreadyPresent(ex))
    {
    }
}

static async Task EnsureDocumentAcknowledgements(AppDbContext db)
{
    try
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS `DocumentAcknowledgements` (
              `AcknowledgementId` int NOT NULL AUTO_INCREMENT,
              `DocumentId` int NOT NULL,
              `RevisionId` int NULL,
              `RevisionNumber` varchar(20) NULL,
              `SentBy` int NOT NULL,
              `RecipientUserId` int NOT NULL,
              `Status` varchar(20) NOT NULL,
              `SentAt` datetime(6) NOT NULL,
              `AcknowledgedAt` datetime(6) NULL,
              PRIMARY KEY (`AcknowledgementId`),
              UNIQUE KEY `IX_DocumentAcknowledgements_Document_Revision_Recipient` (`DocumentId`, `RevisionId`, `RecipientUserId`)
            ) CHARACTER SET utf8mb4
            """);
    }
    catch (Exception ex) when (AlreadyPresent(ex))
    {
    }

    try
    {
        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE `DocumentAcknowledgements` ADD COLUMN `RevisionId` int NULL");
    }
    catch (Exception ex) when (AlreadyPresent(ex))
    {
    }

    try
    {
        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE `DocumentAcknowledgements` ADD COLUMN `RevisionNumber` varchar(20) NULL");
    }
    catch (Exception ex) when (AlreadyPresent(ex))
    {
    }

    try
    {
        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE `DocumentAcknowledgements` DROP INDEX `IX_DocumentAcknowledgements_Document_Recipient`");
    }
    catch (Exception ex) when (AlreadyPresent(ex))
    {
    }

    try
    {
        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE `DocumentAcknowledgements` ADD UNIQUE KEY `IX_DocumentAcknowledgements_Document_Revision_Recipient` (`DocumentId`, `RevisionId`, `RecipientUserId`)");
    }
    catch (Exception ex) when (AlreadyPresent(ex))
    {
    }
}

static async Task EnsureDocumentAccess(AppDbContext db)
{
    try
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS `DocumentAccess` (
              `AccessId` int NOT NULL AUTO_INCREMENT,
              `UserId` int NOT NULL,
              `Scope` varchar(20) NOT NULL,
              `TargetId` int NOT NULL,
              `ActionName` varchar(30) NOT NULL,
              PRIMARY KEY (`AccessId`),
              UNIQUE KEY `IX_DocumentAccess_User_Scope_Target_Action` (`UserId`, `Scope`, `TargetId`, `ActionName`)
            ) CHARACTER SET utf8mb4
            """);
    }
    catch (Exception ex) when (AlreadyPresent(ex))
    {
    }
}

static async Task EnsureDocumentPsCode(AppDbContext db)
{
    try
    {
        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE `Documents` ADD COLUMN `PsCode` varchar(9) NULL");
    }
    catch (Exception ex) when (AlreadyPresent(ex))
    {
    }

    try
    {
        await db.Database.ExecuteSqlRawAsync(
            "CREATE UNIQUE INDEX `IX_Documents_PsCode` ON `Documents` (`PsCode`)");
    }
    catch (Exception ex) when (AlreadyPresent(ex))
    {
    }
}

static async Task EnsureDocumentReviews(AppDbContext db)
{
    try
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS `DocumentReviews` (
              `ReviewId` int NOT NULL AUTO_INCREMENT,
              `DocumentId` int NOT NULL,
              `UserId` int NOT NULL,
              `ReviewText` varchar(2000) CHARACTER SET utf8mb4 NOT NULL,
              `CreatedAt` datetime(6) NOT NULL,
              `UpdatedAt` datetime(6) NULL,
              PRIMARY KEY (`ReviewId`),
              UNIQUE KEY `IX_DocumentReviews_DocumentId_UserId` (`DocumentId`, `UserId`),
              CONSTRAINT `FK_DocumentReviews_Documents_DocumentId` FOREIGN KEY (`DocumentId`) REFERENCES `Documents` (`DocumentId`),
              CONSTRAINT `FK_DocumentReviews_Users_UserId` FOREIGN KEY (`UserId`) REFERENCES `Users` (`UserId`)
            ) CHARACTER SET utf8mb4
            """);
    }
    catch (Exception ex) when (AlreadyPresent(ex))
    {
    }

    await AddReviewColumn(db, "ALTER TABLE `DocumentReviews` ADD COLUMN `RevisionId` int NULL");
    await AddReviewColumn(db, "ALTER TABLE `DocumentReviews` ADD COLUMN `Status` varchar(30) NOT NULL DEFAULT 'Pending'");
    await AddReviewColumn(db, "ALTER TABLE `DocumentReviews` DROP FOREIGN KEY `FK_DocumentReviews_Documents_DocumentId`");
    await AddReviewColumn(db, "ALTER TABLE `DocumentReviews` DROP INDEX `IX_DocumentReviews_DocumentId_UserId`");
    await AddReviewColumn(
        db,
        "CREATE UNIQUE INDEX `IX_DocumentReviews_Document_User_Revision` ON `DocumentReviews` (`DocumentId`, `UserId`, `RevisionId`)");
    await AddReviewColumn(
        db,
        "ALTER TABLE `DocumentReviews` ADD CONSTRAINT `FK_DocumentReviews_Documents_DocumentId` FOREIGN KEY (`DocumentId`) REFERENCES `Documents` (`DocumentId`)");
}

static async Task AddReviewColumn(AppDbContext db, string sql)
{
    try
    {
        await db.Database.ExecuteSqlRawAsync(sql);
    }
    catch (Exception ex) when (AlreadyPresent(ex))
    {
    }
}

static bool AlreadyPresent(Exception ex)
{
    var text = ex.ToString();
    return text.Contains("Duplicate column", StringComparison.OrdinalIgnoreCase)
        || text.Contains("Duplicate key name", StringComparison.OrdinalIgnoreCase)
        || text.Contains("check that column/key exists", StringComparison.OrdinalIgnoreCase)
        || text.Contains("Can't DROP", StringComparison.OrdinalIgnoreCase)
        || text.Contains("Duplicate foreign key constraint name", StringComparison.OrdinalIgnoreCase);
}

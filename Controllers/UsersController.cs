using dmc_software.DBContext;
using dmc_software.Services;
using ICSharpCode.SharpZipLib.Zip;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using static dmc_software.Models.Requests;
using static dmc_software.Models.Requests.CreateDocumentRequest;
using static dmc_software.Models.Tables;

namespace dmc_software.Controllers
{
    [Route("api/users")]
    [ApiController]
    [Authorize]
    public class UsersController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IWebHostEnvironment _environment;
        private readonly IConfiguration _configuration;
        private readonly IDataProtector _externalAccessProtector;
        public UsersController(AppDbContext context, IWebHostEnvironment environment, IConfiguration configuration, IDataProtectionProvider dataProtectionProvider)
        {
            _context = context;
            _environment = environment;
            _configuration = configuration;
            _externalAccessProtector =dataProtectionProvider.CreateProtector("DocuCore.ExternalShareAccess");

        }

        // GET **********************************************************************

        [HttpGet("folders")]
        public async Task<IActionResult> GetFolders()
        {
            int signedIn = GetUserId();
            if (signedIn == 0)
                return Unauthorized(new { message = "Please login." });

            var query = _context.Folders.AsNoTracking();
            var allowedIds = await AllowedFolderIds(signedIn);
            if (allowedIds != null)
            {
                if (allowedIds.Count == 0)
                    return Ok(Array.Empty<object>());
                query = query.Where(folder => allowedIds.Contains(folder.FolderId));
            }

            var folders = await query
                .OrderBy(f => f.FolderName)
                .Select(f => new
                {
                    folderId = f.FolderId,
                    folderName = f.FolderName,
                    parentFolderId = f.ParentFolderId,
                    createdBy = f.CreatedBy,
                    createdAt = f.CreatedAt
                })
                .ToListAsync();

            return Ok(folders);
        }

        [HttpGet("get-folders/{loginUserId}")]
        public async Task<IActionResult> GetFolders(int loginUserId)
        {
            int signedIn = GetUserId();
            if (signedIn == 0)
                return Unauthorized(new { message = "Please login." });
            if (signedIn != loginUserId)
                return StatusCode(403, new { message = "You can only open your own folders." });

            // Get logged-in user
            var user = await _context.Users
                .FirstOrDefaultAsync(u => u.UserId == signedIn);

            if (user == null)
                return NotFound("User not found.");

            IQueryable<Folder> query = _context.Folders;
            var allowedIds = await AllowedFolderIds(signedIn);
            if (allowedIds != null)
            {
                if (allowedIds.Count == 0)
                    return Ok(Array.Empty<object>());
                query = query.Where(folder => allowedIds.Contains(folder.FolderId));
            }

            var folders = await query
                .OrderBy(f => f.FolderName)
                .Select(f => new
                {
                    f.FolderId,
                    f.FolderName,
                    f.ParentFolderId,
                    f.CreatedBy,
                    f.CreatedAt
                })
                .ToListAsync();

            return Ok(folders);
        }

        [HttpGet("document-details/{documentId}")]
        public async Task<IActionResult> GetDocumentDetails(int documentId)
        {
            var document = await _context.Documents
                .FirstOrDefaultAsync(d => d.DocumentId == documentId);

            if (document == null)
                return NotFound("Document not found.");

            if (!await CanReadDocument(GetUserId(), documentId))
                return StatusCode(403, new { message = "You do not have access to this document." });

            int readerId = GetUserId();
            bool seeRevisions = await CanSeeRevisions(readerId, document.OwnerId);
            var currentRevision = null as string;
            int? currentFileId = null;
            var revisionDescription = "";
            if (document.CurrentPublishedRevisionId.HasValue)
            {
                var published = await _context.DocumentRevisions
                    .Where(r => r.RevisionId == document.CurrentPublishedRevisionId)
                    .Select(r => new { r.RevisionNumber, r.FileId, r.RevisionDescription })
                    .FirstOrDefaultAsync();
                currentRevision = published?.RevisionNumber;
                currentFileId = published?.FileId;
                revisionDescription = published?.RevisionDescription ?? "";
            }
            else
            {
                revisionDescription = await _context.DocumentRevisions
                    .Where(r => r.DocumentId == documentId)
                    .OrderByDescending(r => r.RevisionId)
                    .Select(r => r.RevisionDescription)
                    .FirstOrDefaultAsync() ?? "";
            }

            var files = await _context.DocumentFiles
                .Where(f => f.DocumentId == documentId)
                .Select(f => new
                {
                    f.FileId,
                    f.FileName,
                    f.StorageKey,
                    f.ContentType,
                    f.FileSize,
                    f.UploadedBy,
                    f.UploadedAt
                })
                .ToListAsync();

            if (currentFileId == null && files.Count > 0)
                currentFileId = files.Max(f => f.FileId);

            var revisions = await _context.DocumentRevisions
                .Where(r => seeRevisions && r.DocumentId == documentId)
                .OrderBy(r => r.RevisionNumber)
                .Select(r => new
                {
                    r.RevisionId,
                    r.FileId,
                    r.RevisionNumber,
                    r.RevisionDescription,
                    r.Status,
                    r.CreatedBy,
                    r.CreatedAt,
                    r.ApprovedBy,
                    r.ApprovedAt,
                    r.PublishedBy,
                    r.PublishedAt
                })
                .ToListAsync();

            var sharedUsers = await _context.Shares
                .Where(s => s.DocumentId == documentId && s.SharedWithUserId.HasValue)
                .Select(s => new
                {
                    s.SharedWithUserId,
                    s.CanView,
                    s.CanDownload,
                    s.SharedAt
                })
                .ToListAsync();

            var shareUsers = await (
                from share in _context.Shares
                join user in _context.Users on share.SharedWithUserId equals user.UserId
                where share.DocumentId == documentId &&
                      share.SharedWithUserId.HasValue
                select new
                {
                    userId = user.UserId,
                    userName = user.UName,
                    userType = user.UserType ? "Internal" : "External"
                }).ToListAsync();

            return Ok(new
            {
                Document = new
                {
                    document.DocumentId,
                    document.DocumentName,
                    document.DocumentCode,
                    document.PsCode,
                    document.DocumentTypeId,
                    document.DocumentSourceId,
                    document.Description,
                    document.DeptId,
                    document.OwnerId,
                    document.FolderId,
                    document.CurrentPublishedRevisionId,
                    currentRevision,
                    currentFileId,
                    revisionDescription,
                    document.Status,
                    document.EffectiveDate,
                    document.CreatedAt,
                    document.UpdatedAt
                },
                Files = files,
                Revisions = revisions,
                SharedUsers = sharedUsers,
                ShareUsers = shareUsers
            });
        }

        [HttpGet("document-reviews/{documentId}")]
        public async Task<IActionResult> GetDocumentReviews(int documentId)
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });

            if (!await CanReadDocument(userId, documentId))
                return StatusCode(403, new { message = "You do not have access to this document." });

            var reviews = await (
                from review in _context.DocumentReviews
                join user in _context.Users on review.UserId equals user.UserId
                where review.DocumentId == documentId
                orderby review.CreatedAt
                select new
                {
                    review.ReviewId,
                    review.DocumentId,
                    review.RevisionId,
                    review.UserId,
                    employeeId = user.EmployeeId,
                    userName = user.UName,
                    review.ReviewText,
                    review.Status,
                    review.CreatedAt,
                    review.UpdatedAt
                }).ToListAsync();

            int? currentRevisionId = await _context.DocumentRevisions
                .Where(r => r.DocumentId == documentId)
                .OrderByDescending(r => r.RevisionId)
                .Select(r => (int?)r.RevisionId)
                .FirstOrDefaultAsync();

            return Ok(new
            {
                currentRevisionId,
                reviews
            });
        }

        [HttpGet("pending-reviews")]
        public async Task<IActionResult> GetPendingReviews()
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });

            var readyRevisions = await PromoteReadyRevisions();

            var responses = await (
                from review in _context.DocumentReviews
                join document in _context.Documents on review.DocumentId equals document.DocumentId
                join user in _context.Users on review.UserId equals user.UserId
                where document.OwnerId == userId &&
                      (review.Status == "Pending" || review.Status == "Verified")
                orderby review.CreatedAt descending
                select new
                {
                    review.ReviewId,
                    review.DocumentId,
                    document.DocumentName,
                    document.DocumentCode,
                    review.RevisionId,
                    review.UserId,
                    employeeId = user.EmployeeId,
                    userName = user.UName,
                    user.UserType,
                    review.ReviewText,
                    review.Status,
                    awaiting = false
                }).ToListAsync();

            var submittedDocumentIds = await _context.DocumentRevisions.AsNoTracking()
                .Where(revision => revision.Status == "Submitted")
                .Select(revision => revision.DocumentId)
                .Distinct()
                .ToListAsync();

            var shared = await (
                from share in _context.Shares.AsNoTracking()
                join document in _context.Documents.AsNoTracking()
                    on share.DocumentId equals document.DocumentId
                where share.IsActive &&
                      share.CanView &&
                      share.SharedWithUserId == userId &&
                      share.DocumentId.HasValue &&
                      (!share.ExpiresAt.HasValue || share.ExpiresAt > DateTime.UtcNow) &&
                      (document.Status == "Upload" ||
                       submittedDocumentIds.Contains(document.DocumentId))
                select new
                {
                    document.DocumentId,
                    document.DocumentName,
                    document.DocumentCode
                }).Distinct().ToListAsync();

            var me = await _context.Users.AsNoTracking()
                .Where(user => user.UserId == userId)
                .Select(user => new { user.UName, user.EmployeeId, user.UserType })
                .FirstOrDefaultAsync();

            var rows = new List<object>();
            foreach (var item in shared)
            {
                if (readyRevisions.Contains(item.DocumentId)) continue;
                var latest = await _context.DocumentRevisions.AsNoTracking()
                    .Where(revision => revision.DocumentId == item.DocumentId)
                    .OrderByDescending(revision => revision.RevisionId)
                    .Select(revision => new { revision.RevisionId, revision.RevisionNumber })
                    .FirstOrDefaultAsync();
                if (latest == null) continue;
                bool done = await _context.DocumentReviews.AsNoTracking().AnyAsync(review =>
                    review.DocumentId == item.DocumentId &&
                    review.UserId == userId &&
                    review.RevisionId == latest.RevisionId);
                if (done) continue;
                rows.Add(new
                {
                    reviewId = 0,
                    documentId = item.DocumentId,
                    documentName = item.DocumentName,
                    documentCode = item.DocumentCode,
                    revisionId = latest.RevisionId,
                    revisionNumber = latest.RevisionNumber ?? "",
                    userId,
                    employeeId = me == null ? null : me.EmployeeId,
                    userName = me == null ? "" : me.UName,
                    userType = me != null && me.UserType ? "Internal" : "External",
                    reviewText = "",
                    status = "Awaiting",
                    awaiting = true
                });
            }

            var outgoing = await (
                from share in _context.Shares.AsNoTracking()
                join document in _context.Documents.AsNoTracking()
                    on share.DocumentId equals document.DocumentId
                join user in _context.Users.AsNoTracking()
                    on share.SharedWithUserId equals user.UserId
                where share.IsActive &&
                      share.CanView &&
                      share.DocumentId.HasValue &&
                      share.SharedWithUserId.HasValue &&
                      document.OwnerId == userId &&
                      (document.Status == "Upload" ||
                       submittedDocumentIds.Contains(document.DocumentId)) &&
                      (!share.ExpiresAt.HasValue || share.ExpiresAt > DateTime.UtcNow)
                select new
                {
                    document.DocumentId,
                    document.DocumentName,
                    document.DocumentCode,
                    user.UserId,
                    user.UName,
                    user.EmployeeId,
                    user.UserType
                }).ToListAsync();

            var seenWaiting = new HashSet<string>();
            var revisionCache = new Dictionary<int, (int? Id, string Number)>();
            foreach (var group in outgoing.GroupBy(item => item.DocumentId))
            {
                if (readyRevisions.Contains(group.Key)) continue;
                if (!revisionCache.ContainsKey(group.Key))
                {
                    var latest = await _context.DocumentRevisions.AsNoTracking()
                        .Where(revision => revision.DocumentId == group.Key)
                        .OrderByDescending(revision => revision.RevisionId)
                        .Select(revision => new { revision.RevisionId, revision.RevisionNumber })
                        .FirstOrDefaultAsync();
                    revisionCache[group.Key] = latest == null
                        ? (null, "00")
                        : (latest.RevisionId, latest.RevisionNumber ?? "00");
                }
                var revision = revisionCache[group.Key];
                if (revision.Id == null) continue;
                var reviews = await _context.DocumentReviews.AsNoTracking()
                    .Where(review =>
                        review.DocumentId == group.Key &&
                        review.RevisionId == revision.Id)
                    .Select(review => new { review.UserId, review.Status, review.ReviewText, review.ReviewId })
                    .ToListAsync();
                foreach (var item in group)
                {
                    string key = $"{item.DocumentId}:{item.UserId}";
                    if (!seenWaiting.Add(key)) continue;
                    var review = reviews.FirstOrDefault(entry => entry.UserId == item.UserId);
                    bool verified = review != null &&
                        string.Equals(review.Status, "Verified", StringComparison.OrdinalIgnoreCase);
                    bool reviewed = review != null;
                    rows.Add(new
                    {
                        reviewId = review == null ? 0 : review.ReviewId,
                        documentId = item.DocumentId,
                        documentName = item.DocumentName,
                        documentCode = item.DocumentCode,
                        revisionId = revision.Id,
                        revisionNumber = revision.Number,
                        userId = item.UserId,
                        employeeId = item.EmployeeId,
                        userName = item.UName,
                        userType = item.UserType ? "Internal" : "External",
                        reviewText = reviewed ? (review.ReviewText ?? "") : "",
                        status = verified ? "Verified" : reviewed ? "Reviewed" : "Waiting",
                        awaiting = false
                    });
                }
            }

            foreach (var review in responses)
            {
                if (readyRevisions.Contains(review.DocumentId)) continue;
                string key = $"{review.DocumentId}:{review.UserId}";
                if (!seenWaiting.Add(key)) continue;
                if (!revisionCache.ContainsKey(review.DocumentId))
                {
                    var latest = await _context.DocumentRevisions.AsNoTracking()
                        .Where(revision => revision.DocumentId == review.DocumentId)
                        .OrderByDescending(revision => revision.RevisionId)
                        .Select(revision => new { revision.RevisionId, revision.RevisionNumber })
                        .FirstOrDefaultAsync();
                    revisionCache[review.DocumentId] = latest == null
                        ? (null, "00")
                        : (latest.RevisionId, latest.RevisionNumber ?? "00");
                }
                rows.Add(new
                {
                    review.ReviewId,
                    review.DocumentId,
                    review.DocumentName,
                    review.DocumentCode,
                    review.RevisionId,
                    revisionNumber = revisionCache[review.DocumentId].Number,
                    review.UserId,
                    review.employeeId,
                    review.userName,
                    userType = review.UserType ? "Internal" : "External",
                    review.ReviewText,
                    review.Status,
                    awaiting = false
                });
            }

            return Ok(rows);
        }

        [HttpPost("document-verify/{documentId}")]
        public async Task<IActionResult> VerifyDocument(int documentId)
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });

            var document = await _context.Documents
                .FirstOrDefaultAsync(item => item.DocumentId == documentId);
            if (document == null)
                return NotFound(new { message = "Document not found." });
            if (!await CanReviewDocument(userId, document))
                return StatusCode(403, new { message = "Only a recipient can verify this document." });

            var latest = await _context.DocumentRevisions
                .Where(revision => revision.DocumentId == documentId)
                .OrderByDescending(revision => revision.RevisionId)
                .FirstOrDefaultAsync();
            if (latest == null)
                return BadRequest(new { message = "This document has no file to verify." });

            bool already = await _context.DocumentReviews.AnyAsync(item =>
                item.DocumentId == documentId &&
                item.UserId == userId &&
                item.RevisionId == latest.RevisionId);
            if (already)
                return BadRequest(new { message = "You already verified or reviewed this file." });

            _context.DocumentReviews.Add(new DocumentReview
            {
                DocumentId = documentId,
                RevisionId = latest.RevisionId,
                UserId = userId,
                ReviewText = "Verified",
                Status = "Verified",
                CreatedAt = DateTime.Now
            });
            await _context.SaveChangesAsync();
            await PromoteReadyRevisions();
            string verifier = await DisplayName(userId);
            await NotifyOwner(
                document.OwnerId,
                "File verified - DocuCore",
                "<p>Hello,</p>" +
                "<p><b>" + H(verifier) + "</b> verified this file.</p>" +
                DocumentLines(document.DocumentName, document.DocumentCode, latest.RevisionNumber) +
                "<p>Sign in to DocuCore to see the verification.</p>");
            return Ok(new { message = "Verification saved." });
        }

        [HttpPost("document-verify-reminder/{documentId}/{userId}")]
        public async Task<IActionResult> RemindDocumentVerification(int documentId, int userId)
        {
            int signedIn = GetUserId();
            if (signedIn == 0)
                return Unauthorized(new { message = "User not logged in." });

            var document = await _context.Documents.AsNoTracking()
                .FirstOrDefaultAsync(item => item.DocumentId == documentId);
            if (document == null)
                return NotFound(new { message = "Document not found." });
            if (document.OwnerId != signedIn)
                return StatusCode(403, new { message = "Only the person who uploaded this file can send a reminder." });
            string? latestStatus = await _context.DocumentRevisions.AsNoTracking()
                .Where(revision => revision.DocumentId == documentId)
                .OrderByDescending(revision => revision.RevisionId)
                .Select(revision => revision.Status)
                .FirstOrDefaultAsync();
            bool sample = string.Equals(document.Status, "Upload", StringComparison.OrdinalIgnoreCase);
            bool waitingRevision = string.Equals(latestStatus, "Submitted", StringComparison.OrdinalIgnoreCase);
            if (!sample && !waitingRevision)
                return BadRequest(new { message = "A reminder can only be sent while this file is waiting for verification." });

            bool shared = await _context.Shares.AsNoTracking().AnyAsync(share =>
                share.IsActive &&
                share.CanView &&
                share.DocumentId == documentId &&
                share.SharedWithUserId == userId &&
                (!share.ExpiresAt.HasValue || share.ExpiresAt > DateTime.UtcNow));
            if (!shared)
                return BadRequest(new { message = "That user was not sent this file." });

            int? latestId = await _context.DocumentRevisions.AsNoTracking()
                .Where(revision => revision.DocumentId == documentId)
                .OrderByDescending(revision => revision.RevisionId)
                .Select(revision => (int?)revision.RevisionId)
                .FirstOrDefaultAsync();
            if (latestId == null)
                return BadRequest(new { message = "This document has no file to verify." });

            bool done = await _context.DocumentReviews.AsNoTracking().AnyAsync(review =>
                review.DocumentId == documentId &&
                review.UserId == userId &&
                review.RevisionId == latestId);
            if (done)
                return BadRequest(new { message = "This user already verified or reviewed the file." });

            var person = await _context.Users.AsNoTracking()
                .Where(user => user.UserId == userId)
                .Select(user => new { user.Email, user.UName })
                .FirstOrDefaultAsync();
            if (person == null || string.IsNullOrWhiteSpace(person.Email))
                return BadRequest(new { message = "That user has no email address." });

            string? failure = await SendVerificationReminder(
                person.Email.Trim(),
                document.DocumentName,
                document.DocumentCode);
            if (failure != null)
                return StatusCode(500, new { message = failure });

            return Ok(new { message = "Reminder sent." });
        }

        [HttpPost("document-reviews/{documentId}")]
        public async Task<IActionResult> SaveDocumentReview(int documentId,[FromBody] SaveDocumentReviewRequest request)
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });

            string text = (request?.ReviewText ?? "").Trim();
            if (text.Length == 0)
                return BadRequest(new { message = "Write a review before saving." });
            if (text.Length > 2000)
                return BadRequest(new { message = "A review can be at most 2000 characters." });

            var document = await _context.Documents
                .FirstOrDefaultAsync(d => d.DocumentId == documentId);
            if (document == null)
                return NotFound(new { message = "Document not found." });

            var latestRevision = await _context.DocumentRevisions
                .Where(revision => revision.DocumentId == documentId)
                .OrderByDescending(revision => revision.RevisionId)
                .FirstOrDefaultAsync();
            bool waitingRevision = latestRevision != null &&
                string.Equals(latestRevision.Status, "Submitted", StringComparison.OrdinalIgnoreCase);
            if (string.Equals(document.Status, "Published", StringComparison.OrdinalIgnoreCase) &&
                !waitingRevision)
                return await SavePublishedRemark(document, userId, text);

            if (!await CanReviewDocument(userId, document))
                return StatusCode(403, new
                {
                    message = "Only a selected recipient can verify this revision."
                });

            var latest = await _context.DocumentRevisions
                .Where(r => r.DocumentId == documentId)
                .OrderByDescending(r => r.RevisionId)
                .FirstOrDefaultAsync();
            if (latest == null)
                return BadRequest(new { message = "This document has no revision to review." });

            bool already = await _context.DocumentReviews.AnyAsync(item =>
                item.DocumentId == documentId &&
                item.UserId == userId &&
                item.RevisionId == latest.RevisionId);
            if (already)
                return BadRequest(new { message = "You already reviewed this revision." });

            var review = new DocumentReview
            {
                DocumentId = documentId,
                RevisionId = latest.RevisionId,
                UserId = userId,
                ReviewText = text,
                Status = "Pending",
                CreatedAt = DateTime.Now
            };
            _context.DocumentReviews.Add(review);

            await _context.SaveChangesAsync();
            await PromoteReadyRevisions();
            string reviewer = await DisplayName(userId);
            await NotifyOwner(
                document.OwnerId,
                "Verification remarks - DocuCore",
                "<p>Hello,</p>" +
                "<p><b>" + H(reviewer) + "</b> wrote verification remarks.</p>" +
                DocumentLines(document.DocumentName, document.DocumentCode, latest.RevisionNumber) +
                "<p><b>Remarks:</b><br/>" + H(text).Replace("\n", "<br/>") + "</p>");
            return Ok(new
            {
                message = "Review saved.",
                reviewId = review.ReviewId
            });
        }

        [HttpGet("folder-documents/{folderId}")]
        public async Task<IActionResult> GetFolderDocuments(int folderId)
        {
            bool folderExists = await _context.Folders
                .AnyAsync(f => f.FolderId == folderId);

            if (!folderExists)
                return NotFound("Folder not found.");

            if (!await CanReadFolder(GetUserId(), folderId))
                return StatusCode(403, new { message = "You do not have access to this folder." });

            int readerId = GetUserId();
            int readerRole = await GetRoleId(readerId);
            var documentsQuery = _context.Documents
                .AsNoTracking()
                .Where(d => d.FolderId == folderId);
            if (readerRole is not (1 or 2))
            {
                bool hasLibrary = await HasPermission(readerId, "View");
                bool sharedFolder = hasLibrary &&
                    (await SharedFolderTree(readerId)).Contains(folderId);
                if (!sharedFolder)
                {
                    bool folderGrant = hasLibrary && (
                        await FolderGrantCovers(readerId, folderId, "View") ||
                        await FolderGrantCovers(readerId, folderId, "Upload"));
                    documentsQuery = documentsQuery.Where(document =>
                        document.OwnerId == readerId ||
                        (hasLibrary &&
                         document.Status == "Published" &&
                         (folderGrant ||
                          _context.DocumentAccess.Any(access =>
                              access.UserId == readerId &&
                              access.ActionName == "View" &&
                              ((access.Scope == "Document" &&
                                access.TargetId == document.DocumentId) ||
                               (access.Scope == "Type" &&
                                access.TargetId == document.DocumentTypeId))))));
                }
            }

            var documents = await documentsQuery
                .OrderByDescending(d => d.CreatedAt)
                .Select(d => new
                {
                    documentId = d.DocumentId,
                    documentName = d.DocumentName,
                    documentCode = d.DocumentCode,
                    psCode = d.PsCode,
                    documentTypeId = d.DocumentTypeId,
                    documentSourceId = d.DocumentSourceId,
                    description = d.Description,
                    deptId = d.DeptId,
                    ownerId = d.OwnerId,
                    folderId = d.FolderId,
                    status = d.Status,
                    effectiveDate = d.EffectiveDate,
                    createdAt = d.CreatedAt,
                    updatedAt = d.UpdatedAt,
                    currentRevision = _context.DocumentRevisions
                        .Where(r => d.CurrentPublishedRevisionId.HasValue &&
                                    r.RevisionId == d.CurrentPublishedRevisionId)
                        .Select(r => r.RevisionNumber)
                        .FirstOrDefault(),
                    fileName = _context.DocumentFiles
                        .Where(f => f.DocumentId == d.DocumentId)
                        .OrderByDescending(f => f.FileId)
                        .Select(f => f.FileName)
                        .FirstOrDefault(),
                    contentType = _context.DocumentFiles
                        .Where(f => f.DocumentId == d.DocumentId)
                        .OrderByDescending(f => f.FileId)
                        .Select(f => f.ContentType)
                        .FirstOrDefault()
                })
                .ToListAsync();

            return Ok(documents);
        }

        [HttpGet("document-file/{fileId}")]
        public async Task<IActionResult> DownloadDocumentFile(int fileId, [FromQuery] string? download)
        {
            var file = await _context.DocumentFiles
                .AsNoTracking()
                .FirstOrDefaultAsync(f => f.FileId == fileId);

            if (file == null)
                return NotFound("File not found.");

            int readerId = GetUserId();
            bool saving = string.Equals(download, "true", StringComparison.OrdinalIgnoreCase);
            if (!await CanReadFile(readerId, file))
                return StatusCode(403, new { message = "You do not have access to this file." });
            if (saving && !await CanSaveFile(readerId, file))
                return StatusCode(403, new { message = "You don't have permission to download this file." });

            if (!TryGetStoredFile(file.StorageKey, out string fullPath))
                return NotFound("File not found.");

            var bytes = await System.IO.File.ReadAllBytesAsync(fullPath);
            var contentType = string.IsNullOrWhiteSpace(file.ContentType)
     ? "application/octet-stream"
     : file.ContentType;
            if (!contentType.Contains('/'))
            {
                contentType = contentType.Trim().TrimStart('.').ToLowerInvariant() switch
                {
                    "pdf" => "application/pdf",
                    "png" => "image/png",
                    "jpg" or "jpeg" => "image/jpeg",
                    "gif" => "image/gif",
                    "doc" => "application/msword",
                    "docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                    "xls" => "application/vnd.ms-excel",
                    "xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    "ppt" => "application/vnd.ms-powerpoint",
                    "pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
                    "txt" => "text/plain",
                    _ => "application/octet-stream"
                };
            }

          

            return File(bytes, contentType, file.FileName);
        }

        [HttpGet("adminstatus-list")]
        public async Task<IActionResult> GetAdminDocuments()
        {
            int userId = GetUserId();

            if (userId == 0)
                return Unauthorized();

            int roleId = await GetRoleId(userId);

            if (roleId != 2)
                return StatusCode(403, new { message = "Only Admin can access this list." });

            await PromoteReadyRevisions();

            var documents = await _context.Documents
                .AsNoTracking()
                .Where(d => d.Status == "Submitted" || d.Status == "Approved")
                .Select(d => new
                {
                    d.DocumentId,
                    d.DocumentName,
                    d.DocumentCode,
                    d.PsCode,
                    d.DocumentTypeId,
                    d.DeptId,
                    d.OwnerId,
                    d.FolderId,
                    d.Status
                })
                .ToListAsync();

            var documentIds = documents.Select(d => d.DocumentId).ToList();
            var shareRows = documentIds.Count == 0
                ? []
                : await (
                    from share in _context.Shares
                    join user in _context.Users on share.SharedWithUserId equals user.UserId
                    where share.DocumentId.HasValue &&
                          documentIds.Contains(share.DocumentId.Value) &&
                          share.SharedWithUserId.HasValue
                    select new
                    {
                        DocumentId = share.DocumentId!.Value,
                        user.UserId,
                        user.UName
                    }).ToListAsync();
            var folderIds = documents
                .Where(document => document.FolderId.HasValue)
                .Select(document => document.FolderId!.Value)
                .Distinct()
                .ToList();
            var folderNames = folderIds.Count == 0
                ? new Dictionary<int, string>()
                : (await _context.Folders.AsNoTracking()
                    .Where(folder => folderIds.Contains(folder.FolderId))
                    .Select(folder => new { folder.FolderId, folder.FolderName })
                    .ToListAsync())
                    .ToDictionary(folder => folder.FolderId, folder => folder.FolderName ?? "");

            var payload = new List<object>();
            foreach (var document in documents)
            {
                var people = shareRows
                    .Where(row => row.DocumentId == document.DocumentId)
                    .GroupBy(row => row.UserId)
                    .Select(group => group.First())
                    .ToList();
                var shareUsers = new List<object>();
                foreach (var person in people)
                {
                    shareUsers.Add(new
                    {
                        userId = person.UserId,
                        userName = person.UName ?? "",
                        hasFolderAccess = await CanOpenSharedFile(
                            person.UserId,
                            document.OwnerId,
                            document.FolderId,
                            document.DocumentId,
                            document.DocumentTypeId)
                    });
                }
                payload.Add(new
                {
                    document.DocumentId,
                    document.DocumentName,
                    document.DocumentCode,
                    document.PsCode,
                    document.DocumentTypeId,
                    document.DeptId,
                    document.OwnerId,
                    document.FolderId,
                    folderName = document.FolderId is int folderId &&
                        folderNames.TryGetValue(folderId, out var name)
                        ? name
                        : "",
                    document.Status,
                    shareUsers
                });
            }

            return Ok(payload);
        }
       
        [HttpGet("mtstatus-list")]
        public async Task<IActionResult> GetMTDocuments()
        {
            int userId = GetUserId();

            if (userId == 0)
                return Unauthorized();

            int roleId = await GetRoleId(userId);

            if (roleId != 1)
                return StatusCode(403, new { message = "Only MT can access this list." });

            var documents = await _context.Documents
                .AsNoTracking()
                .Where(d => d.Status == "Approved" || d.Status == "Published")
                .Select(d => new
                {
                    d.DocumentId,
                    d.DocumentName,
                    d.DocumentCode,
                    d.PsCode,
                    d.DocumentTypeId,
                    d.DeptId,
                    d.OwnerId,
                    d.FolderId,
                    d.Status
                })
                .ToListAsync();

            return Ok(documents);
        }

        [HttpGet("shared-with-me")]
        public async Task<IActionResult> GetSharedWithMe()
        {
            if (!int.TryParse(
                User.FindFirst("UserId")?.Value ??
                User.FindFirst(ClaimTypes.NameIdentifier)?.Value,
                out int userId))
            {
                return Unauthorized(new { message = "Invalid user session." });
            }

            var shares = await _context.Shares
                .Where(s =>
                    s.SharedWithUserId == userId &&
                    s.IsActive &&
                    s.CanView &&
                    (!s.ExpiresAt.HasValue ||
                     s.ExpiresAt.Value > DateTime.UtcNow))
                .OrderByDescending(s => s.SharedAt)
                .ToListAsync();

            // Get all folders
            var allFolders = await _context.Folders
                .Select(f => new
                {
                    f.FolderId,
                    f.ParentFolderId
                })
                .ToListAsync();

            var result = new List<object>();

            foreach (var share in shares)
            {
                string itemName;
                string itemType;

                string documentStatus = "";
                if (share.DocumentId.HasValue)
                {
                    var document = await _context.Documents
                        .Where(d => d.DocumentId == share.DocumentId.Value)
                        .Select(d => new { d.DocumentName, d.Status })
                        .FirstOrDefaultAsync();

                    if (document == null)
                        continue;

                    bool published = string.Equals(
                        document.Status, "Published", StringComparison.OrdinalIgnoreCase);
                    bool approved = string.Equals(
                        document.Status, "Approved", StringComparison.OrdinalIgnoreCase);
                    bool sample = string.Equals(
                        document.Status, "Upload", StringComparison.OrdinalIgnoreCase);
                    if (!published && !approved && !sample)
                        continue;

                    itemName = document.DocumentName;
                    itemType = "Document";
                    documentStatus = document.Status ?? "";
                }
                else if (share.FolderId.HasValue)
                {
                    var folder = await _context.Folders
                        .FirstOrDefaultAsync(f =>
                            f.FolderId == share.FolderId.Value);

                    if (folder == null)
                        continue;

                    // Get selected folder and all nested subfolders
                    var folderIds = new HashSet<int>
            {
                share.FolderId.Value
            };

                    bool changed = true;

                    while (changed)
                    {
                        changed = false;

                        var childIds = allFolders
                            .Where(f =>
                                f.ParentFolderId.HasValue &&
                                folderIds.Contains(f.ParentFolderId.Value))
                            .Select(f => f.FolderId)
                            .ToList();

                        foreach (var id in childIds)
                        {
                            if (folderIds.Add(id))
                                changed = true;
                        }
                    }

                    // Check all documents in folder hierarchy
                    bool allPublished = await _context.Documents
                        .Where(d =>
                            d.FolderId.HasValue &&
                            folderIds.Contains(d.FolderId.Value))
                        .AllAsync(d => d.Status == "Published");

                    if (!allPublished)
                        continue;

                    itemName = folder.FolderName;
                    itemType = "Folder";
                }
                else
                {
                    continue;
                }

                var sharedByName = await _context.Users
                    .Where(u => u.UserId == share.SharedBy)
                    .Select(u => u.UName)
                    .FirstOrDefaultAsync();

                result.Add(new
                {
                    share.ShareId,
                    ItemType = itemType,
                    ItemName = itemName,
                    share.FolderId,
                    share.DocumentId,
                    share.SharedBy,
                    SharedByName = sharedByName,
                    share.SharedWithUserId,
                    share.CanView,
                    share.CanDownload,
                    share.SharedAt,
                    share.ExpiresAt,
                    share.IsActive,
                    documentStatus
                });
            }

            return Ok(new
            {
                message = "Published shared documents and folders retrieved successfully.",
                totalCount = result.Count,
                data = result
            });
        }

        [HttpGet("shared-by-me")]
        public async Task<IActionResult> GetSharedByMe()
        {
            if (!int.TryParse(
                User.FindFirst("UserId")?.Value ??
                User.FindFirst(ClaimTypes.NameIdentifier)?.Value,
                out int userId))
            {
                return Unauthorized(new { message = "Invalid user session." });
            }

            var shares = await _context.Shares
                .Where(s =>
                    s.SharedBy == userId &&
                    s.IsActive &&
                    (!s.ExpiresAt.HasValue ||
                     s.ExpiresAt.Value > DateTime.UtcNow))
                .ToListAsync();

            var allFolders = await _context.Folders
                .Select(f => new
                {
                    f.FolderId,
                    f.ParentFolderId
                })
                .ToListAsync();

            var groupedShares = shares
                .GroupBy(s => new
                {
                    s.FolderId,
                    s.DocumentId
                })
                .ToList();

            var result = new List<object>();

            foreach (var group in groupedShares)
            {
                var firstShare = group.First();

                string itemName;
                string itemType;

                string documentStatus = "";
                if (firstShare.DocumentId.HasValue)
                {
                    var document = await _context.Documents
                        .Where(d => d.DocumentId == firstShare.DocumentId.Value)
                        .Select(d => new { d.DocumentName, d.Status })
                        .FirstOrDefaultAsync();

                    if (document == null)
                        continue;

                    bool published = string.Equals(
                        document.Status, "Published", StringComparison.OrdinalIgnoreCase);
                    bool approved = string.Equals(
                        document.Status, "Approved", StringComparison.OrdinalIgnoreCase);
                    bool sample = string.Equals(
                        document.Status, "Upload", StringComparison.OrdinalIgnoreCase);
                    if (!published && !approved && !sample)
                        continue;

                    itemName = document.DocumentName;
                    itemType = "Document";
                    documentStatus = document.Status ?? "";
                }
                else if (firstShare.FolderId.HasValue)
                {
                    var folder = await _context.Folders
                        .FirstOrDefaultAsync(f =>
                            f.FolderId == firstShare.FolderId.Value);

                    if (folder == null)
                        continue;

                    var folderIds = new HashSet<int>
            {
                firstShare.FolderId.Value
            };

                    bool changed = true;

                    while (changed)
                    {
                        changed = false;

                        var childIds = allFolders
                            .Where(f =>
                                f.ParentFolderId.HasValue &&
                                folderIds.Contains(f.ParentFolderId.Value))
                            .Select(f => f.FolderId)
                            .ToList();

                        foreach (var id in childIds)
                        {
                            if (folderIds.Add(id))
                                changed = true;
                        }
                    }

                    bool allPublished = await _context.Documents
                        .Where(d =>
                            d.FolderId.HasValue &&
                            folderIds.Contains(d.FolderId.Value))
                        .AllAsync(d => d.Status == "Published");

                    if (!allPublished)
                        continue;

                    itemName = folder.FolderName;
                    itemType = "Folder";
                }
                else
                {
                    continue;
                }

                var recipientIds = group
                    .Select(s => s.SharedWithUserId)
                    .Distinct()
                    .ToList();

                var recipients = await _context.Users
                    .Where(u => recipientIds.Contains(u.UserId))
                    .Select(u => new
                    {
                        u.UserId,
                        u.UName
                    })
                    .ToListAsync();

                result.Add(new
                {
                    ItemType = itemType,
                    ItemName = itemName,
                    firstShare.FolderId,
                    firstShare.DocumentId,
                    SharedBy = userId,
                    TotalSharedUsers = recipients.Count,
                    SharedWithUsers = recipients,
                    Shares = group.Select(s => new
                    {
                        s.ShareId,
                        s.SharedWithUserId,
                        s.RecipientEmail,
                        s.CanView,
                        s.CanDownload,
                        s.SharedAt,
                        s.ExpiresAt
                    }).ToList(),
                    documentStatus
                });
            }

            return Ok(new
            {
                message = "Published shared documents and folders retrieved successfully.",
                totalCount = result.Count,
                data = result
            });
        }

        [AllowAnonymous]
        [HttpGet("external-document-details")]
        public async Task<IActionResult> GetExternalDocumentDetails([FromQuery] string? accessToken)
        {
            var share = await FindExternalShare(accessToken);

            if (share == null)
            {
                return Unauthorized(new
                {
                    message = "This sharing link has been revoked or expired."
                });
            }

            if (!share.CanView)
            {
                return StatusCode(403, new
                {
                    message = "You do not have permission to view this document."
                });
            }

            if (!share.DocumentId.HasValue)
            {
                return BadRequest(new
                {
                    message = "This share is not for an individual document."
                });
            }

            var document = await _context.Documents
                .FirstOrDefaultAsync(d =>
                    d.DocumentId == share.DocumentId.Value);

            if (document == null)
            {
                return NotFound(new
                {
                    message = "Document not found."
                });
            }

            // Get the selected published revision.
            var revision = share.RevisionId.HasValue
                ? await _context.DocumentRevisions.FirstOrDefaultAsync(r =>
                    r.RevisionId == share.RevisionId.Value &&
                    r.DocumentId == document.DocumentId &&
                    r.Status == "Published")
                : null;

            // If no revision was saved in Share, get latest published revision.
            if (!share.RevisionId.HasValue)
            {
                revision = await _context.DocumentRevisions
                    .Where(r =>
                        r.DocumentId == document.DocumentId &&
                        r.Status == "Published")
                    .OrderByDescending(r => r.RevisionId)
                    .FirstOrDefaultAsync();
            }

            if (revision == null)
            {
                return NotFound(new
                {
                    message = "Published document revision not found."
                });
            }

            var documentTypeName = await _context.DocumentTypes
                .Where(t => t.DocTypeId == document.DocumentTypeId)
                .Select(t => t.DocTypeName)
                .FirstOrDefaultAsync();

            var sharedBy = await _context.Users
                .Where(u => u.UserId == share.SharedBy)
                .Select(u => u.UName)
                .FirstOrDefaultAsync();

            return Ok(new
            {
                documentId = document.DocumentId,
                documentName = document.DocumentName,
                documentCode = document.DocumentCode,
                documentTypeName,
                description = document.Description,
                revisionId = revision.RevisionId,
                revisionNumber = revision.RevisionNumber,
                sharedBy,
                canView = share.CanView,
                canDownload = share.CanDownload,
                sharedAt = share.SharedAt,
                expiresAt = share.ExpiresAt
            });
        }

        [AllowAnonymous]
        [HttpGet("external-document-file")]
        public async Task<IActionResult> GetExternalDocumentFile([FromQuery] bool download = false,[FromQuery] string? accessToken = null)
        {
            var share = await FindExternalShare(accessToken);

            if (share == null)
            {
                return Unauthorized(new
                {
                    message = "This sharing link has been revoked or expired."
                });
            }

            // 3. Check permissions
            if (download && !share.CanDownload)
            {
                return StatusCode(403, new
                {
                    message = "Download permission is not available."
                });
            }

            if (!download && !share.CanView)
            {
                return StatusCode(403, new
                {
                    message = "View permission is not available."
                });
            }

            if (!share.DocumentId.HasValue)
            {
                return BadRequest(new
                {
                    message = "This share is not for an individual document."
                });
            }

            // 4. Get selected published revision
            var revision = share.RevisionId.HasValue
                ? await _context.DocumentRevisions.FirstOrDefaultAsync(r =>
                    r.RevisionId == share.RevisionId.Value &&
                    r.DocumentId == share.DocumentId.Value &&
                    r.Status == "Published")
                : null;

            // If Share.RevisionId is empty, use latest published revision
            if (!share.RevisionId.HasValue)
            {
                revision = await _context.DocumentRevisions
                    .Where(r =>
                        r.DocumentId == share.DocumentId.Value &&
                        r.Status == "Published")
                    .OrderByDescending(r => r.RevisionId)
                    .FirstOrDefaultAsync();
            }

            if (revision == null)
            {
                return NotFound(new
                {
                    message = "Published document revision not found."
                });
            }

            // 5. Get file through DocumentRevision.FileId
            var file = await _context.DocumentFiles
                .FirstOrDefaultAsync(f =>
                    f.FileId == revision.FileId &&
                    f.DocumentId == share.DocumentId.Value);

            if (file == null)
            {
                return NotFound(new
                {
                    message = "Document file not found."
                });
            }

            // 6. Resolve file location inside DocuCoreStorage
            string storageRoot = Path.GetFullPath(
                Path.Combine(
                    _environment.ContentRootPath,
                    "DocuCoreStorage"));

            string filePath = Path.GetFullPath(
                Path.Combine(
                    storageRoot,
                    file.StorageKey.Replace(
                        '/',
                        Path.DirectorySeparatorChar)));

            // Prevent StorageKey from escaping the storage folder
            string relativePath = Path.GetRelativePath(
                storageRoot,
                filePath);

            if (relativePath == ".." ||
                relativePath.StartsWith(
                    ".." + Path.DirectorySeparatorChar) ||
                Path.IsPathRooted(relativePath))
            {
                return BadRequest(new
                {
                    message = "Invalid document storage location."
                });
            }

            if (!System.IO.File.Exists(filePath))
            {
                return NotFound(new
                {
                    message = "Physical document file not found."
                });
            }

            // 7. Determine content type
            var provider = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();

            string contentType = file.ContentType ?? "";

            if (!contentType.Contains('/') &&
                provider.TryGetContentType(file.FileName, out var mappedType))
            {
                contentType = mappedType;
            }

            if (string.IsNullOrWhiteSpace(contentType) ||
                !contentType.Contains('/'))
            {
                contentType = "application/octet-stream";
            }

            if (download)
            {
                string zipPath = ShareZipPath(share.ShareId);
                if (!System.IO.File.Exists(zipPath) &&
                    string.IsNullOrWhiteSpace(share.AccessPasswordHash))
                {
                    await CreateShareZip(share, null);
                }

                if (System.IO.File.Exists(zipPath))
                {
                    string zipName = Path.GetFileNameWithoutExtension(file.FileName);
                    if (string.IsNullOrWhiteSpace(zipName)) zipName = "document";
                    return PhysicalFile(
                        zipPath,
                        "application/zip",
                        zipName + ".zip");
                }

                if (!string.IsNullOrWhiteSpace(share.AccessPasswordHash))
                {
                    return NotFound(new
                    {
                        message = "The protected file is not ready. Share the document again."
                    });
                }
            }

            if (!string.IsNullOrWhiteSpace(share.AccessPasswordHash))
            {
                return StatusCode(403, new
                {
                    message = "This file is password protected. Download the zip."
                });
            }

            return PhysicalFile(
                filePath,
                contentType,
                enableRangeProcessing: true);
        }

        [HttpGet("notifications")]
        public async Task<IActionResult> GetNotifications()
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "Please login." });

            var rows = await _context.Notifications.AsNoTracking()
                .Where(item => item.UserId == userId && !item.IsRead)
                .OrderByDescending(item => item.CreatedAt)
                .Select(item => new
                {
                    notificationId = item.NotificationId,
                    title = item.Title,
                    message = item.Message,
                    createdAt = item.CreatedAt
                })
                .ToListAsync();
            return Ok(rows);
        }

        [HttpPut("notifications/read-all")]
        public async Task<IActionResult> MarkAllNotificationsRead()
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "Please login." });

            var rows = await _context.Notifications
                .Where(item => item.UserId == userId && !item.IsRead)
                .ToListAsync();
            foreach (var row in rows)
                row.IsRead = true;
            await _context.SaveChangesAsync();
            return Ok(new { message = "Notifications marked as read." });
        }

        [HttpPut("notifications/{id:int}/read")]
        public async Task<IActionResult> MarkNotificationRead(int id)
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "Please login." });

            var row = await _context.Notifications.FirstOrDefaultAsync(item =>
                item.NotificationId == id && item.UserId == userId);
            if (row == null)
                return NotFound(new { message = "Notification was not found." });
            row.IsRead = true;
            await _context.SaveChangesAsync();
            return Ok(new { message = "Notification marked as read." });
        }

        [HttpGet("revision-history")]
        public async Task<IActionResult> GetRevisionHistory()
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "Please login." });

            int roleId = await GetRoleId(userId);
            bool seeAll = roleId is 1 or 2;

            var rows = _context.DocumentRevisions.AsNoTracking()
                .Join(
                    _context.Documents.AsNoTracking(),
                    revision => revision.DocumentId,
                    document => document.DocumentId,
                    (revision, document) => new { revision, document });

            if (!seeAll)
            {
                rows = rows.Where(row => row.document.OwnerId == userId);
            }

            var history = await rows
                .OrderByDescending(row => row.revision.CreatedAt)
                .Select(row => new
                {
                    revisionId = row.revision.RevisionId,
                    documentId = row.document.DocumentId,
                    documentName = row.document.DocumentName,
                    documentCode = row.document.DocumentCode,
                    psCode = row.document.PsCode,
                    revisionNumber = row.revision.RevisionNumber,
                    description = row.revision.RevisionDescription,
                    status = row.revision.Status,
                    createdBy = row.revision.CreatedBy,
                    createdAt = row.revision.CreatedAt,
                    approvedAt = row.revision.ApprovedAt,
                    publishedAt = row.revision.PublishedAt,
                    ownerId = row.document.OwnerId,
                    documentStatus = row.document.Status,
                    documentSourceId = row.document.DocumentSourceId,
                    fileId = row.revision.FileId,
                    currentPublishedRevision = _context.DocumentRevisions
                        .Where(r => row.document.CurrentPublishedRevisionId.HasValue &&
                                    r.RevisionId == row.document.CurrentPublishedRevisionId)
                        .Select(r => r.RevisionNumber)
                        .FirstOrDefault(),
                    fileName = _context.DocumentFiles
                        .Where(file => file.FileId == row.revision.FileId)
                        .Select(file => file.FileName)
                        .FirstOrDefault(),
                    contentType = _context.DocumentFiles
                        .Where(file => file.FileId == row.revision.FileId)
                        .Select(file => file.ContentType)
                        .FirstOrDefault()
                })
                .ToListAsync();

            return Ok(history);
        }

        [HttpGet("document-revision/{documentId}")]
        public async Task<IActionResult> GetDocumentRevisions(int documentId)
        {
            try
            {
                var document = await _context.Documents
                    .FirstOrDefaultAsync(d => d.DocumentId == documentId);

                if (document == null)
                    return NotFound(new { message = "Document not found." });

                if (!await CanSeeRevisions(GetUserId(), document.OwnerId))
                    return StatusCode(403, new
                    {
                        message = "Only the creator, Admin, or MT can see these revisions."
                    });

                var revisions = await _context.DocumentRevisions
                    .Where(r => r.DocumentId == documentId)
                    .OrderByDescending(r => r.RevisionId)
                    .ToListAsync();

                // Get associated files
                var fileIds = revisions.Select(r => r.FileId).Distinct().ToList();

                var files = await _context.DocumentFiles
                    .Where(f => fileIds.Contains(f.FileId))
                    .ToDictionaryAsync(f => f.FileId);

                // Get associated users
                var userIds = revisions
                    .SelectMany(r => new int?[]
                    {
                r.CreatedBy,
                r.ApprovedBy,
                r.PublishedBy
                    })
                    .Where(id => id.HasValue)
                    .Select(id => id!.Value)
                    .Distinct()
                    .ToList();

                var users = await _context.Users
                    .Where(u => userIds.Contains(u.UserId))
                    .ToDictionaryAsync(u => u.UserId, u => u.UName);

                var result = revisions.Select(r =>
                {
                    files.TryGetValue(r.FileId, out var file);

                    return new
                    {
                        r.RevisionId,
                        r.DocumentId,
                        r.RevisionNumber,
                        r.RevisionDescription,
                        r.Status,

                        r.CreatedBy,
                        CreatedByName = users.GetValueOrDefault(r.CreatedBy),
                        r.CreatedAt,

                        r.ApprovedBy,
                        ApprovedByName = r.ApprovedBy.HasValue
                            ? users.GetValueOrDefault(r.ApprovedBy.Value)
                            : null,
                        r.ApprovedAt,

                        r.PublishedBy,
                        PublishedByName = r.PublishedBy.HasValue
                            ? users.GetValueOrDefault(r.PublishedBy.Value)
                            : null,
                        r.PublishedAt,

                        File = file == null ? null : new
                        {
                            file.FileId,
                            file.FileName,
                            file.ContentType,
                            file.FileSize,
                            file.StorageKey
                        }
                    };
                }).ToList();

                return Ok(new
                {
                    documentId = document.DocumentId,
                    documentName = document.DocumentName,
                    documentCode = document.DocumentCode,
                    totalRevisions = result.Count,
                    currentPublishedRevision = result
                        .FirstOrDefault(r => r.Status == "Published")?.RevisionNumber,
                    revisions = result
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Error retrieving document revisions.",
                    error = ex.Message
                });
            }
        }
      
        [HttpGet("document-access")]
        public async Task<IActionResult> GetDocumentAccess()
        {
            int signedIn = GetUserId();
            if (signedIn == 0)
                return Unauthorized(new { message = "Please login." });
            if (await GetRoleId(signedIn) != 2)
                return StatusCode(403, new { message = "Only an admin can view document access." });

            var rows = await (
                from access in _context.DocumentAccess.AsNoTracking()
                join user in _context.Users.AsNoTracking() on access.UserId equals user.UserId
                orderby access.AccessId descending
                select new
                {
                    userId = access.UserId,
                    userName = user.UName,
                    scope = access.Scope,
                    targetId = access.TargetId,
                    actionName = access.ActionName
                }).ToListAsync();

            return Ok(rows);
        }

        [HttpPost("document-access")]
        public async Task<IActionResult> SaveDocumentAccess([FromBody] SaveDocumentAccessRequest request)
        {
            int signedIn = GetUserId();
            if (signedIn == 0)
                return Unauthorized(new { message = "Please login." });
            if (await GetRoleId(signedIn) != 2)
                return StatusCode(403, new { message = "Only an admin can set document access." });
            if (request == null || request.UserIds.Count == 0 || request.TargetId <= 0)
                return BadRequest(new { message = "Choose users and a folder, document, or type." });

            var scope = request.Scope?.Trim() ?? "";
            if (scope != "Folder" && scope != "Document" && scope != "Type")
                return BadRequest(new { message = "Choose a folder, a document, or a document type." });

            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "View", "Download", "Upload"
            };
            var actions = request.Actions
                .Select(action => action?.Trim() ?? "")
                .Where(action => allowed.Contains(action))
                .Select(action => allowed.First(name => name.Equals(action, StringComparison.OrdinalIgnoreCase)))
                .Distinct()
                .ToList();
            if (scope == "Folder")
                actions = actions.Where(action => action == "Upload").ToList();
            else if (scope == "Document")
                actions = actions.Where(action => action is "View" or "Download").ToList();
            if (actions.Count == 0)
                return BadRequest(new { message = scope == "Folder"
                    ? "A folder grant can only be Upload."
                    : scope == "Document"
                        ? "A file grant can only be View or Download."
                        : "Choose at least one action." });

            var userIds = request.UserIds.Where(id => id > 0).Distinct().ToList();
            var knownUsers = await _context.Users
                .Where(user => userIds.Contains(user.UserId))
                .Select(user => user.UserId)
                .ToListAsync();
            if (knownUsers.Count == 0)
                return BadRequest(new { message = "Choose a valid user." });

            foreach (var userId in knownUsers)
            {
                foreach (var action in actions)
                {
                    if (!await HasPermission(userId, action))
                        return BadRequest(new { message = $"That account does not have {action}, so it cannot be granted." });
                }
            }

            foreach (var userId in knownUsers)
            {
                foreach (var action in actions)
                {
                    bool exists = await _context.DocumentAccess.AnyAsync(row =>
                        row.UserId == userId &&
                        row.Scope == scope &&
                        row.TargetId == request.TargetId &&
                        row.ActionName == action);
                    if (exists) continue;
                    _context.DocumentAccess.Add(new DocumentAccess
                    {
                        UserId = userId,
                        Scope = scope,
                        TargetId = request.TargetId,
                        ActionName = action
                    });
                }
            }

            await _context.SaveChangesAsync();
            var targetName = await AuditTargetName(scope, request.TargetId);
            await AuditLogWriter.Write(
                _context,
                User,
                "Permission set",
                $"{scope} {targetName}: {string.Join(", ", actions)} for {knownUsers.Count} user{(knownUsers.Count == 1 ? "" : "s")}");
            return Ok(new { message = "Access saved." });
        }

        [HttpPost("document-access/remove")]
        public async Task<IActionResult> RemoveDocumentAccess([FromBody] SaveDocumentAccessRequest request)
        {
            int signedIn = GetUserId();
            if (signedIn == 0)
                return Unauthorized(new { message = "Please login." });
            if (await GetRoleId(signedIn) != 2)
                return StatusCode(403, new { message = "Only an admin can remove document access." });
            if (request == null)
                return BadRequest(new { message = "Access to remove is required." });

            var scope = request.Scope?.Trim() ?? "";
            var rows = await _context.DocumentAccess
                .Where(row =>
                    row.Scope == scope &&
                    row.TargetId == request.TargetId &&
                    request.UserIds.Contains(row.UserId) &&
                    request.Actions.Contains(row.ActionName))
                .ToListAsync();
            _context.DocumentAccess.RemoveRange(rows);
            await _context.SaveChangesAsync();
            return Ok(new { message = "Access removed." });
        }

        // POST**********************************************************************

        [HttpPost("create-folders")]
        public async Task<IActionResult> CreateFolder([FromBody] CreateFolderRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.FolderName))
            {
                return BadRequest(new { message = "Folder name is required." });
            }

            // 1. Get logged-in user ID
            var userIdClaim = User.FindFirst("UserId")?.Value?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (!int.TryParse(userIdClaim, out int userId))
            {
                return Unauthorized(new { message = "Invalid login session." });
            }

            // 2. Check whether user exists
            bool userExists = await _context.Users
                .AnyAsync(u => u.UserId == userId);

            if (!userExists)
            {
                return BadRequest(new { message = "Invalid user." });
            }

            if (!await HasPermission(userId, "Create"))
            {
                return StatusCode(403, new
                {
                    message = "You don't have create permission."
                });
            }

            // 5. Check parent folder
            if (request.ParentFolderId.HasValue)
            {
                bool parentExists = await _context.Folders
                    .AnyAsync(f => f.FolderId == request.ParentFolderId.Value);

                if (!parentExists)
                {
                    return NotFound(new { message = "Parent folder not found." });
                }
            }

            string folderName = request.FolderName.Trim();

            // 6. Check duplicate folder
            bool folderExists = await _context.Folders.AnyAsync(f =>
                f.FolderName == folderName &&
                f.ParentFolderId == request.ParentFolderId);

            if (folderExists)
            {
                return Conflict(new
                {
                    message = "Folder already exists in this location."
                });
            }

            // 7. Create folder
            var folder = new Folder
            {
                FolderName = folderName,
                ParentFolderId = request.ParentFolderId,
                CreatedBy = userId,
                CreatedAt = DateTime.UtcNow
            };

            _context.Folders.Add(folder);
            await _context.SaveChangesAsync();
            await AuditLogWriter.Write(_context, User, "Folder created", folder.FolderName);

            return Ok(new
            {
                message = "Folder created successfully.",
                folderId = folder.FolderId,
                folderName = folder.FolderName,
                parentFolderId = folder.ParentFolderId
            });
        }
      
        [HttpPost("create-document")]
        public async Task<IActionResult> CreateDocument([FromForm] CreateDocumentRequest request)
            {
                if (string.IsNullOrWhiteSpace(request.DocumentName))
                    return BadRequest("Document name is required.");

                if (string.IsNullOrWhiteSpace(request.DocumentCode))
                    return BadRequest("Document code is required.");

                var psCode = request.PsCode?.Trim() ?? "";
                if (!System.Text.RegularExpressions.Regex.IsMatch(psCode, "^1619[0-9]{5}$"))
                    return BadRequest("PS code must be 9 digits and start with 1619.");

                int signedIn = GetUserId();
                if (signedIn == 0)
                    return Unauthorized(new { message = "Please login." });
                if (request.CreatedBy != signedIn)
                    return StatusCode(403, "You can only create a document as yourself.");

                // Check user
                var user = await _context.Users
                    .FirstOrDefaultAsync(u => u.UserId == signedIn);

                if (user == null)
                    return BadRequest("Invalid user.");

                var uploadAction = await _context.Actions
                    .FirstOrDefaultAsync(a => a.ActionName == "Upload");

                if (uploadAction == null)
                    return BadRequest("Upload action is not configured.");

                bool canUpload = await _context.Permissions
                    .AnyAsync(p =>
                        p.UId == request.CreatedBy &&
                        p.ActionId == uploadAction.ActionId &&
                        p.IsAllowed);

                if (!canUpload)
                    return StatusCode(403, "You don't have permission to upload documents.");

                int creatorRole = await GetRoleId(signedIn);
                if (creatorRole is not (1 or 2))
                {
                    if (!await HasPermission(signedIn, "View"))
                        return StatusCode(403, "You don't have library access.");
                    bool folderGrant = request.FolderId is int folderId &&
                        await FolderGrantCovers(signedIn, folderId, "Upload");
                    bool typeGrant = await HasScopeAccess(
                        signedIn,
                        "Type",
                        request.DocumentTypeId,
                        "Upload");
                    if (!folderGrant && !typeGrant)
                        return StatusCode(403, "You don't have upload access for this folder or document type.");
                }

                bool hasFile = request.File != null && request.File.Length > 0;

                // Check duplicate document code
                bool codeExists = await _context.Documents
                    .AnyAsync(d => d.DocumentCode == request.DocumentCode);

                if (codeExists)
                    return BadRequest("Document code already exists.");

                bool psExists = await _context.Documents
                    .AnyAsync(d => d.PsCode == psCode);

                if (psExists)
                    return BadRequest("PS code already exists.");

                // Check folder if provided
                if (request.FolderId.HasValue)
                {
                    bool folderExists = await _context.Folders
                        .AnyAsync(f => f.FolderId == request.FolderId.Value);

                    if (!folderExists)
                        return BadRequest("Folder not found.");
                }

                // Check recipients if provided
                var recipientIds = (request.RecipientIds ?? new List<int>())
                    .Distinct()
                    .ToList();

                if (recipientIds.Count > 0)
                {
                    var existingIds = await _context.Users
                        .Where(u => recipientIds.Contains(u.UserId))
                        .Select(u => u.UserId)
                        .ToListAsync();

                    if (existingIds.Count != recipientIds.Count)
                        return BadRequest("One or more recipients are invalid.");
                }

                string documentStatus = hasFile ? "Upload" : "Draft";

                string? savedFilePath = null;

                await using var transaction =
                    await _context.Database.BeginTransactionAsync();

                try
                {
                    // 1. Create Document
                    var document = new Document
                    {
                        DocumentName = request.DocumentName.Trim(),
                        DocumentCode = request.DocumentCode.Trim(),
                        PsCode = psCode,
                        Description = request.Description,
                        DocumentTypeId = request.DocumentTypeId,
                        DocumentSourceId = request.DocumentSourceId,
                        DeptId = request.DeptId,
                        OwnerId = request.CreatedBy,
                        FolderId = request.FolderId,
                        Status = documentStatus,
                        EffectiveDate = request.EffectiveDate,
                        CreatedAt = DateTime.Now,
                        UpdatedAt = null
                    };

                    _context.Documents.Add(document);
                    await _context.SaveChangesAsync();

                    int fileId = 0;

                    // 2. Save file if attached
                    if (hasFile)
                    {
                        string extension =
                            Path.GetExtension(request.File!.FileName);

                        string uniqueFileName =
                            Guid.NewGuid().ToString("N") + extension;

                        string storageKey =
                            $"documents/{document.DocumentId}/00/{uniqueFileName}";

                        string storageRoot = Path.Combine(
                            _environment.ContentRootPath,
                            "DocuCoreStorage");

                        string fullPath = Path.Combine(
                            storageRoot,
                            storageKey.Replace("/", Path.DirectorySeparatorChar.ToString()));

                        string? directory = Path.GetDirectoryName(fullPath);

                        if (!string.IsNullOrEmpty(directory))
                            Directory.CreateDirectory(directory);

                        await using (var stream = new FileStream(
                            fullPath, FileMode.Create))
                        {
                            await request.File.CopyToAsync(stream);
                        }

                        savedFilePath = fullPath;

                        // 3. Create DocumentFile
                        var documentFile = new DocumentFile
                        {
                            DocumentId = document.DocumentId,
                            FolderId = request.FolderId,
                            FileName = Path.GetFileName(request.File.FileName),
                            StorageKey = storageKey,
                            ContentType = Path.GetExtension(request.File.FileName).ToLowerInvariant(),
                            FileSize = request.File.Length,
                            UploadedBy = request.CreatedBy,
                            UploadedAt = DateTime.Now
                        };

                        _context.DocumentFiles.Add(documentFile);
                        await _context.SaveChangesAsync();

                        fileId = documentFile.FileId;

                        // 4. Create initial revision (00)
                        var revision = new DocumentRevision
                        {
                            DocumentId = document.DocumentId,
                            FileId = fileId,
                            RevisionNumber = "00",
                            RevisionDescription = "Initial revision",
                            Status = "Upload",
                            CreatedBy = request.CreatedBy,
                            CreatedAt = DateTime.Now
                        };

                        _context.DocumentRevisions.Add(revision);
                    }

                    // 5. Create recipient shares if recipients are selected
                    foreach (var recipientId in recipientIds)
                    {
                        var share = new Share
                        {
                            DocumentId = document.DocumentId,
                            FolderId = null,
                            SharedBy = request.CreatedBy,
                            SharedWithUserId = recipientId,
                            CanView = true,
                            CanDownload = false,
                            SharedAt = DateTime.Now,
                            ExpiresAt = null,
                            IsActive = true
                        };

                        _context.Shares.Add(share);
                    }

                    await _context.SaveChangesAsync();

                    await transaction.CommitAsync();

                    await AuditLogWriter.Write(
                        _context,
                        User,
                        "Document uploaded",
                        $"{document.DocumentName} ({document.DocumentCode})");

                    string? emailNotice = null;
                    if (hasFile &&
                        recipientIds.Count > 0 &&
                        savedFilePath != null &&
                        System.IO.File.Exists(savedFilePath))
                    {
                        emailNotice = await EmailFileToRecipients(
                            recipientIds,
                            document.DocumentName,
                            document.DocumentCode);
                    }

                    return Ok(new
                    {
                        message = emailNotice ?? "Document created successfully.",
                        documentId = document.DocumentId,
                        documentName = document.DocumentName,
                        status = document.Status,
                        fileId = fileId == 0 ? (int?)null : fileId,
                        revisionNumber = hasFile ? "v1" : null,
                        recipients = recipientIds
                    });
                }
                catch
                {
                    await transaction.RollbackAsync();

                    if (savedFilePath != null &&
                        System.IO.File.Exists(savedFilePath))
                    {
                        System.IO.File.Delete(savedFilePath);
                    }

                    throw;
                }
            }

        [HttpPost("upload-document-file")]
        public async Task<IActionResult> UploadDocumentFile([FromForm] UploadDocumentFileRequest request)
        {
            if (request.File == null || request.File.Length == 0)
                return BadRequest("Please select a file.");

            var document = await _context.Documents
                .FirstOrDefaultAsync(d => d.DocumentId == request.DocumentId);

            if (document == null)
                return NotFound("Document not found.");

            int signedIn = GetUserId();
            if (signedIn == 0)
                return Unauthorized(new { message = "Please login." });
            if (request.UploadedBy != signedIn)
                return StatusCode(403, "You can only upload a file as yourself.");

            // Check Upload permission
            var uploadAction = await _context.Actions
                .FirstOrDefaultAsync(a => a.ActionName == "Upload");

            if (uploadAction == null)
                return BadRequest("Upload action is not configured.");

            bool canUpload = await _context.Permissions.AnyAsync(p =>
                p.UId == request.UploadedBy &&
                p.ActionId == uploadAction.ActionId &&
                p.IsAllowed);

            if (!canUpload && !(request.ForRevision && document.OwnerId == signedIn))
                return StatusCode(403, "Upload permission denied.");

            int uploadRole = await GetRoleId(signedIn);
            if (uploadRole is not (1 or 2) &&
                document.OwnerId != signedIn &&
                (!await HasPermission(signedIn, "View") ||
                 !await HasDocumentAccess(signedIn, document, "Upload")))
                return StatusCode(403, "You don't have upload access for this document.");

            if (!request.ForRevision && document.Status != "Draft")
                return BadRequest("Only draft documents can receive their initial file.");

            string extension = Path.GetExtension(request.File.FileName);
            string uniqueName = Guid.NewGuid().ToString("N") + extension;

            string storageKey = request.ForRevision
                ? $"documents/{document.DocumentId}/revisions/{uniqueName}"
                : $"documents/{document.DocumentId}/00/{uniqueName}";

            string storageRoot = Path.Combine(
                _environment.ContentRootPath, "DocuCoreStorage");

            string fullPath = Path.Combine(
                storageRoot,
                storageKey.Replace("/", Path.DirectorySeparatorChar.ToString()));

            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

            try
            {
                await using (var stream = new FileStream(fullPath, FileMode.Create))
                {
                    await request.File.CopyToAsync(stream);
                }

                await using var transaction =
                    await _context.Database.BeginTransactionAsync();

                var documentFile = new DocumentFile
                {
                    DocumentId = document.DocumentId,
                    FolderId = document.FolderId,
                    FileName = Path.GetFileName(request.File.FileName),
                    StorageKey = storageKey,
                    ContentType = Path.GetExtension(request.File.FileName).ToLowerInvariant(),
                    FileSize = request.File.Length,
                    UploadedBy = request.UploadedBy,
                    UploadedAt = DateTime.Now
                };

                _context.DocumentFiles.Add(documentFile);
                await _context.SaveChangesAsync();

                if (request.ForRevision)
                {
                    document.UpdatedAt = DateTime.Now;
                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                    await AuditLogWriter.Write(
                        _context,
                        User,
                        "Revision uploaded",
                        $"{document.DocumentName} ({document.DocumentCode})");
                    return Ok(new
                    {
                        message = "Revision file uploaded.",
                        documentId = document.DocumentId,
                        fileId = documentFile.FileId
                    });
                }

                var revision = new DocumentRevision
                {
                    DocumentId = document.DocumentId,
                    FileId = documentFile.FileId,
                    RevisionNumber = "00",
                    RevisionDescription = "Initial revision",
                    Status = "Upload",
                    CreatedBy = request.UploadedBy,
                    CreatedAt = DateTime.Now
                };

                _context.DocumentRevisions.Add(revision);

                document.Status = "Upload";
                document.UpdatedAt = DateTime.Now;

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
                await AuditLogWriter.Write(
                    _context,
                    User,
                    "Document uploaded",
                    $"{document.DocumentName} ({document.DocumentCode})");

                var uploadRecipients = await _context.Shares.AsNoTracking()
                    .Where(share =>
                        share.IsActive &&
                        share.CanView &&
                        share.DocumentId == document.DocumentId &&
                        share.SharedWithUserId.HasValue &&
                        (!share.ExpiresAt.HasValue || share.ExpiresAt > DateTime.UtcNow))
                    .Select(share => share.SharedWithUserId!.Value)
                    .Distinct()
                    .ToListAsync();
                if (uploadRecipients.Count > 0)
                {
                    await EmailFileToRecipients(
                        uploadRecipients,
                        document.DocumentName,
                        document.DocumentCode);
                }

                return Ok(new
                {
                    message = "File uploaded successfully.",
                    documentId = document.DocumentId,
                    fileId = documentFile.FileId,
                    revisionNumber = revision.RevisionNumber,
                    status = document.Status
                });
            }
            catch
            {
                if (System.IO.File.Exists(fullPath))
                    System.IO.File.Delete(fullPath);

                throw;
            }
        }
      
        [HttpPost("share-create")]
        public async Task<IActionResult> CreateShare([FromBody] CreateShareRequest request)
        {
            // 1. Validate target
            if ((request.FolderId == null && request.DocumentId == null) ||
                (request.FolderId != null && request.DocumentId != null))
            {
                return BadRequest(new
                {
                    message = "Select either a folder or a document."
                });
            }

            // 2. Validate recipient
            bool isInternal = request.SharedWithUserId.HasValue;
            bool isExternal = !string.IsNullOrWhiteSpace(request.RecipientEmail);

            if (isInternal == isExternal)
            {
                return BadRequest(new
                {
                    message = "Provide either SharedWithUserId or RecipientEmail."
                });
            }

            if (isExternal &&
                !System.Net.Mail.MailAddress.TryCreate(request.RecipientEmail, out _))
            {
                return BadRequest(new
                {
                    message = "Enter a valid email address."
                });
            }

            if (request.ExpiresAt.HasValue &&
                request.ExpiresAt.Value <= DateTime.UtcNow)
            {
                return BadRequest(new
                {
                    message = "Expiry date must be in the future."
                });
            }

            if (!request.CanView)
            {
                return BadRequest(new
                {
                    message = "View permission is required for sharing."
                });
            }

            if (!int.TryParse(
                User.FindFirst("UserId")?.Value ??
                User.FindFirst(ClaimTypes.NameIdentifier)?.Value,
                out int sharedBy))
            {
                return Unauthorized(new
                {
                    message = "Invalid user session."
                });
            }
            // 3. Check sender's Share permission
            bool canShare = await _context.Permissions
                .Where(p => p.UId == sharedBy && p.IsAllowed)
                .Join(
                    _context.Actions,
                    p => p.ActionId,
                    a => a.ActionId,
                    (p, a) => a.ActionName)
                .AnyAsync(a => a == "Share");

            if (!canShare)
            {
                return StatusCode(403, new
                {
                    message = "You don't have Share permission."
                });
            }

            // 4. Determine recipient permissions
            bool canView;
            bool canDownload;

            if (isInternal)
            {
                bool recipientExists = await _context.Users
                    .AnyAsync(u => u.UserId == request.SharedWithUserId.Value);

                if (!recipientExists)
                {
                    return NotFound(new
                    {
                        message = "Shared user not found."
                    });
                }

                if (sharedBy == request.SharedWithUserId.Value)
                {
                    return BadRequest(new
                    {
                        message = "You cannot share with yourself."
                    });
                }

                var recipientPermissions = await _context.Permissions
                    .Where(p =>
                        p.UId == request.SharedWithUserId.Value &&
                        p.IsAllowed)
                    .Join(
                        _context.Actions,
                        p => p.ActionId,
                        a => a.ActionId,
                        (p, a) => a.ActionName)
                    .ToListAsync();

                canView = recipientPermissions.Contains("View");

                canDownload =
                    request.CanDownload &&
                    recipientPermissions.Contains("Download");

                if (!canView)
                {
                    return BadRequest(new
                    {
                        message = "The selected user does not have View permission."
                    });
                }
            }
            else
            {
                // External permissions are selected by the internal sender
                canView = request.CanView;
                canDownload = request.CanDownload;
            }
            int? shareRevisionId = null;
            // 5. Check individual document
            if (request.DocumentId.HasValue)
            {
                var document = await _context.Documents
                    .FirstOrDefaultAsync(d =>
                        d.DocumentId == request.DocumentId.Value);

                if (document == null)
                {
                    return NotFound(new
                    {
                        message = "Document not found."
                    });
                }

                var receivedDocument = await _context.Shares.AnyAsync(s =>
                    s.IsActive &&
                    s.DocumentId == document.DocumentId &&
                    s.SharedWithUserId == sharedBy);

                if (document.OwnerId != sharedBy && !receivedDocument)
                {
                    return StatusCode(403, new
                    {
                        message = "Only the document creator can share this document."
                    });
                }

                bool publishedDocument = string.Equals(
                    document.Status,
                    "Published",
                    StringComparison.OrdinalIgnoreCase);
                bool sampleDocument = string.Equals(
                    document.Status,
                    "Upload",
                    StringComparison.OrdinalIgnoreCase);
                if (!publishedDocument && !sampleDocument)
                {
                    return BadRequest(new
                    {
                        message = "Only published documents can be shared. An uploaded document can be shared as a sample until it is submitted."
                    });
                }

                // Published shares use a published revision. Sample shares use the latest revision.
                var revision = publishedDocument && request.RevisionId.HasValue
                    ? await _context.DocumentRevisions.FirstOrDefaultAsync(r =>
                        r.RevisionId == request.RevisionId.Value &&
                        r.DocumentId == document.DocumentId &&
                        r.Status == "Published")
                    : null;

                if (revision == null)
                {
                    revision = await _context.DocumentRevisions
                        .Where(r =>
                            r.DocumentId == document.DocumentId &&
                            (!publishedDocument || r.Status == "Published"))
                        .OrderByDescending(r => r.RevisionId)
                        .FirstOrDefaultAsync();
                }

                if (revision == null)
                {
                    return BadRequest(new
                    {
                        message = "Published revision not found for this document."
                    });
                }

                shareRevisionId = revision.RevisionId;
            }

            // 6. Check folder and nested subfolders
            if (request.FolderId.HasValue)
            {
                var folder = await _context.Folders
                    .FirstOrDefaultAsync(f =>
                        f.FolderId == request.FolderId.Value);

                if (folder == null)
                {
                    return NotFound(new
                    {
                        message = "Folder not found."
                    });
                }

                var receivedFolder = await _context.Shares.AnyAsync(s =>
                    s.IsActive &&
                    s.FolderId == folder.FolderId &&
                    s.SharedWithUserId == sharedBy);

                if (folder.CreatedBy != sharedBy && !receivedFolder)
                {
                    return StatusCode(403, new
                    {
                        message = "Only the folder creator can share this folder."
                    });
                }

                var allFolders = await _context.Folders
                    .Select(f => new
                    {
                        f.FolderId,
                        f.ParentFolderId
                    })
                    .ToListAsync();

                var folderIds = new HashSet<int>
        {
            request.FolderId.Value
        };

                bool foundChildren = true;

                while (foundChildren)
                {
                    foundChildren = false;

                    var childIds = allFolders
                        .Where(f =>
                            f.ParentFolderId.HasValue &&
                            folderIds.Contains(f.ParentFolderId.Value))
                        .Select(f => f.FolderId)
                        .ToList();

                    foreach (var childId in childIds)
                    {
                        if (folderIds.Add(childId))
                        {
                            foundChildren = true;
                        }
                    }
                }

                var documents = await _context.Documents
                    .Where(d =>
                        d.FolderId.HasValue &&
                        folderIds.Contains(d.FolderId.Value))
                    .Select(d => new
                    {
                        d.DocumentId,
                        d.DocumentName,
                        d.Status
                    })
                    .ToListAsync();

                var unpublishedDocuments = documents
                    .Where(d => !string.Equals(
                        d.Status,
                        "Published",
                        StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (unpublishedDocuments.Any())
                {
                    return BadRequest(new
                    {
                        message = "All documents inside the selected folder and its subfolders must be published before sharing.",
                        unpublishedDocuments
                    });
                }
            }

            // 7. Check existing active share
            bool alreadyShared = await _context.Shares
                .AnyAsync(s =>
                    s.IsActive &&
                    (
                        (isInternal &&
                         s.SharedWithUserId == request.SharedWithUserId) ||
                        (isExternal &&
                         s.RecipientEmail == request.RecipientEmail)
                    ) &&
                    (
                        (request.FolderId.HasValue &&
                         s.FolderId == request.FolderId.Value) ||
                        (request.DocumentId.HasValue &&
                         s.DocumentId == request.DocumentId.Value)
                    ));

            if (alreadyShared)
            {
                return BadRequest(new
                {
                    message = "This folder or document is already shared with this recipient."
                });
            }

            // 8. Generate secure token for external sharing
            string? accessToken = null;
            string? tokenHash = null;

            if (isExternal)
            {
                byte[] tokenBytes = System.Security.Cryptography.RandomNumberGenerator
                    .GetBytes(32);

                accessToken = Convert.ToBase64String(tokenBytes)
                    .TrimEnd('=')
                    .Replace('+', '-')
                    .Replace('/', '_');

                using var sha256 =
                    System.Security.Cryptography.SHA256.Create();

                tokenHash = Convert.ToHexString(
                    sha256.ComputeHash(
                        System.Text.Encoding.UTF8.GetBytes(accessToken)));
            }
           
            // 9. Create share
            var share = new Share
            {
                FolderId = request.FolderId,
                DocumentId = request.DocumentId,
                RevisionId = shareRevisionId,

                SharedBy = sharedBy,
                SharedWithUserId = isInternal
                    ? request.SharedWithUserId
                    : null,

                RecipientEmail = isExternal
                    ? request.RecipientEmail!.Trim()
                    : null,

                CanView = canView,
                CanDownload = isExternal ? true : canView && canDownload,

                AccessTokenHash = tokenHash,
                AccessPasswordHash = isExternal &&
                    !string.IsNullOrWhiteSpace(request.AccessPassword)
                    ? BCrypt.Net.BCrypt.HashPassword(request.AccessPassword)
                    : null,
                SharedAt = DateTime.UtcNow,
                ExpiresAt = request.ExpiresAt,

                IsActive = true
            };

            _context.Shares.Add(share);
            await _context.SaveChangesAsync();

            if (isExternal &&
                share.DocumentId.HasValue &&
                !string.IsNullOrWhiteSpace(request.AccessPassword))
            {
                try
                {
                    await CreateShareZip(share, request.AccessPassword);
                }
                catch
                {
                    share.IsActive = false;
                    await _context.SaveChangesAsync();
                    return StatusCode(500, new
                    {
                        message = "Could not prepare the shared file."
                    });
                }
            }

            // 10. Send email for external sharing
            if (isExternal)
            {
                try
                {
                    var emailSettings = _configuration
                        .GetSection("EmailSettings");

                    string fromEmail = emailSettings["FromEmail"]!;
                    string fromName = emailSettings["FromName"] ?? "DocuCore";
                    string smtpHost = emailSettings["SmtpHost"]!;
                    int smtpPort = int.Parse(emailSettings["SmtpPort"]!);
                    string smtpUsername = emailSettings["Username"]!;
                    string smtpPassword = emailSettings["Password"]!;

                    string frontendUrl = emailSettings["FrontendBaseUrl"]!;

                    string accessUrl =
                        $"{frontendUrl.TrimEnd('/')}/external-access/{accessToken}";

                    string documentName = "Shared Folder";

                    if (request.DocumentId.HasValue)
                    {
                        documentName = await _context.Documents
                            .Where(d => d.DocumentId == request.DocumentId.Value)
                            .Select(d => d.DocumentName)
                            .FirstAsync();
                    }

                    string passwordNote = string.IsNullOrWhiteSpace(request.AccessPassword)
                        ? ""
                        : "<p>The download is a zip file. Enter the sharing password when that zip opens. The correct password opens the file.</p>";

                    string emailBody = $@"
                <h3>Hello,</h3>
                <p>A document has been shared with you through DocuCore.</p>
                <p><b>Document:</b> {System.Net.WebUtility.HtmlEncode(documentName)}</p>
                <p>
                    <a href='{System.Net.WebUtility.HtmlEncode(accessUrl)}'>
                        Open shared document
                    </a>
                </p>
                <p>Open the link to see the document details, then download the file. The download is a zip containing that file.</p>
                {passwordNote}
                <p>Regards,<br/>DocuCore</p>";

                    using var message = new System.Net.Mail.MailMessage();

                    message.From = new System.Net.Mail.MailAddress(
                        fromEmail, fromName);

                    await RecordNotices(
                        new[] { request.RecipientEmail!.Trim() },
                        "A document has been shared with you - DocuCore",
                        "A document has been shared with you: " + documentName);
                    message.To.Add(request.RecipientEmail!.Trim());
                    message.Subject = "A document has been shared with you - DocuCore";
                    message.Body = emailBody;
                    message.IsBodyHtml = true;

                    using var smtp = new System.Net.Mail.SmtpClient(
                        smtpHost, smtpPort);

                    smtp.EnableSsl = true;
                    smtp.Credentials =
                        new System.Net.NetworkCredential(
                            smtpUsername, smtpPassword);

                    await smtp.SendMailAsync(message);
                }
                catch (Exception)
                {
                    // Deactivate the share if email delivery fails
                    share.IsActive = false;
                    await _context.SaveChangesAsync();

                    return StatusCode(500, new
                    {
                        message = "Share record could not be emailed. Please check email configuration and try again."
                    });
                }
            }

            return Ok(new
            {
                message = isExternal
                    ? "Document shared and email sent successfully."
                    : "Shared successfully.",

                shareId = share.ShareId,
                folderId = share.FolderId,
                documentId = share.DocumentId,
                revisionId = share.RevisionId,
                sharedBy = share.SharedBy,
                sharedWithUserId = share.SharedWithUserId,
                recipientEmail = share.RecipientEmail,
                canView = share.CanView,
                canDownload = share.CanDownload,
                sharedAt = share.SharedAt,
                expiresAt = share.ExpiresAt,
                isActive = share.IsActive
            });
        }

        [AllowAnonymous]
        [HttpPost("verify-external-password")]
        public async Task<IActionResult> VerifyExternalPassword([FromBody] VerifyExternalPasswordRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.AccessToken) ||
                string.IsNullOrWhiteSpace(request.Password))
            {
                return BadRequest(new
                {
                    message = "Access token and password are required."
                });
            }

            // Hash the access token received from the email link
            string tokenHash = Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(request.AccessToken)));

            // Find the share using the token hash
            var share = await _context.Shares
                .FirstOrDefaultAsync(s =>
                    s.AccessTokenHash == tokenHash &&
                    s.IsActive &&
                    (!s.ExpiresAt.HasValue ||
                     s.ExpiresAt.Value > DateTime.UtcNow));

            if (share == null)
            {
                return Unauthorized(new
                {
                    message = "This sharing link is invalid, revoked, or expired."
                });
            }

            // Check viewing permission
            if (!share.CanView)
            {
                return StatusCode(403, new
                {
                    message = "You do not have permission to view this document."
                });
            }

            // Verify password
            if (string.IsNullOrWhiteSpace(share.AccessPasswordHash) ||
                !BCrypt.Net.BCrypt.Verify(
                    request.Password,
                    share.AccessPasswordHash))
            {
                return BadRequest(new
                {
                    message = "Incorrect password."
                });
            }

            // Create temporary verified-access ticket
            DateTimeOffset ticketExpiry =
                DateTimeOffset.UtcNow.AddMinutes(15);

            if (share.ExpiresAt.HasValue)
            {
                var shareExpiry = new DateTimeOffset(
                    DateTime.SpecifyKind(
                        share.ExpiresAt.Value,
                        DateTimeKind.Utc));

                if (shareExpiry < ticketExpiry)
                    ticketExpiry = shareExpiry;
            }

            string ticketData =
                $"{share.ShareId}|{ticketExpiry.ToUnixTimeSeconds()}";

            string protectedTicket =
                _externalAccessProtector.Protect(ticketData);

            // Store verified ticket in HttpOnly cookie
            Response.Cookies.Append(
                "DocuCoreExternalAccess",
                protectedTicket,
                new CookieOptions
                {
                    HttpOnly = true,
                    Secure = Request.IsHttps,
                    SameSite = SameSiteMode.Lax,
                    Expires = ticketExpiry,
                    Path = "/api/users"
                });

            return Ok(new
            {
                message = "Password verified successfully.",
                accessGranted = true,
                canView = share.CanView,
                canDownload = share.CanDownload,
                expiresAt = share.ExpiresAt
            });
        }

        [HttpPost("upload-revision-file")]
        public async Task<IActionResult> UploadRevisionFile([FromForm] UploadDocumentFileRequest request)
        {
            if (request.File == null || request.File.Length == 0)
                return BadRequest(new { message = "Please select a file." });

            var document = await _context.Documents
                .FirstOrDefaultAsync(d => d.DocumentId == request.DocumentId);

            if (document == null)
                return NotFound(new { message = "Document not found." });

            int signedIn = GetUserId();
            if (signedIn == 0)
                return Unauthorized(new { message = "Please login." });
            if (request.UploadedBy != signedIn)
                return StatusCode(403, new { message = "You can only upload a file as yourself." });

            if (document.OwnerId != signedIn && !await HasPermission(signedIn, "Upload"))
                return StatusCode(403, new { message = "Upload permission denied." });

            int revisionRole = await GetRoleId(signedIn);
            if (revisionRole is not (1 or 2) &&
                document.OwnerId != signedIn &&
                (!await HasPermission(signedIn, "View") ||
                 !await HasDocumentAccess(signedIn, document, "Upload")))
                return StatusCode(403, new { message = "You don't have upload access for this document." });

            string extension = Path.GetExtension(request.File.FileName);
            string uniqueName = Guid.NewGuid().ToString("N") + extension;
            string storageKey = $"documents/{document.DocumentId}/revisions/{uniqueName}";
            string storageRoot = Path.Combine(_environment.ContentRootPath, "DocuCoreStorage");
            string fullPath = Path.Combine(
                storageRoot,
                storageKey.Replace("/", Path.DirectorySeparatorChar.ToString()));

            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

            try
            {
                await using (var stream = new FileStream(fullPath, FileMode.Create))
                {
                    await request.File.CopyToAsync(stream);
                }

                var documentFile = new DocumentFile
                {
                    DocumentId = document.DocumentId,
                    FolderId = document.FolderId,
                    FileName = Path.GetFileName(request.File.FileName),
                    StorageKey = storageKey,
                    ContentType = extension.ToLowerInvariant(),
                    FileSize = request.File.Length,
                    UploadedBy = signedIn,
                    UploadedAt = DateTime.UtcNow
                };

                _context.DocumentFiles.Add(documentFile);
                document.UpdatedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                await AuditLogWriter.Write(
                    _context,
                    User,
                    "Revision uploaded",
                    $"{document.DocumentName} ({document.DocumentCode})");

                return Ok(new
                {
                    message = "Revision file uploaded.",
                    fileId = documentFile.FileId
                });
            }
            catch
            {
                if (System.IO.File.Exists(fullPath))
                    System.IO.File.Delete(fullPath);
                throw;
            }
        }

        [HttpPost("create-revision/{documentId}")]
        public async Task<IActionResult> CreateRevision(int documentId,[FromBody] CreateRevisionRequest request)
        {
            try
            {
                // 1. Get logged-in user
                var userIdValue = User.FindFirst("UserId")?.Value
                    ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

                if (!int.TryParse(userIdValue, out int userId))
                    return Unauthorized(new { message = "Invalid user session." });

                // 2. Check document
                var document = await _context.Documents
                    .FirstOrDefaultAsync(d => d.DocumentId == documentId);

                if (document == null)
                    return NotFound(new { message = "Document not found." });

                if (document.OwnerId != userId)
                    return StatusCode(403, new
                    {
                        message = "Only the user who created this document can upload a revision."
                    });

                bool waiting = await _context.DocumentRevisions.AnyAsync(r =>
                    r.DocumentId == documentId &&
                    (r.Status == "Submitted" || r.Status == "Approved"));
                if (waiting)
                    return BadRequest(new
                    {
                        message = "A revision is already waiting for approval or publish."
                    });

                // 3. Check uploaded file
                var file = await _context.DocumentFiles
                    .FirstOrDefaultAsync(f =>
                        f.FileId == request.FileId &&
                        f.DocumentId == documentId);

                if (file == null)
                    return BadRequest(new
                    {
                        message = "Uploaded file not found for this document."
                    });

                // 4. Prevent using the same file in multiple revisions
                bool fileAlreadyUsed = await _context.DocumentRevisions
                    .AnyAsync(r => r.FileId == request.FileId);

                if (fileAlreadyUsed)
                    return BadRequest(new
                    {
                        message = "This file is already assigned to a revision."
                    });

                // 5. Get latest revision number
                var latestRevision = await _context.DocumentRevisions
                    .Where(r => r.DocumentId == documentId)
                    .OrderByDescending(r => r.RevisionId)
                    .FirstOrDefaultAsync();

                int nextRevision = 1;
                if (latestRevision != null)
                {
                    var digits = new string(
                        latestRevision.RevisionNumber.Where(char.IsDigit).ToArray());
                    if (!int.TryParse(digits, out int lastNumber))
                        return BadRequest(new
                        {
                            message = "Existing revision number is invalid."
                        });
                    nextRevision = lastNumber == 0 ? 1 : lastNumber + 1;
                }

                // 6. Create revision
                var revision = new DocumentRevision
                {
                    DocumentId = documentId,
                    FileId = request.FileId,
                    RevisionNumber = "v" + nextRevision,
                    RevisionDescription = request.RevisionDescription,
                    Status = "Submitted",
                    CreatedBy = userId,
                    CreatedAt = DateTime.UtcNow
                };

                _context.DocumentRevisions.Add(revision);

                var pendingReviews = await _context.DocumentReviews
                    .Where(r => r.DocumentId == documentId && r.Status == "Pending")
                    .ToListAsync();
                foreach (var item in pendingReviews)
                    item.Status = "Revised";

                await _context.SaveChangesAsync();
                await PromoteReadyRevisions();

                string revisionLines = DocumentLines(
                    document.DocumentName,
                    document.DocumentCode,
                    revision.RevisionNumber);
                var revisionRecipients = await ShareRecipientEmails(documentId);
                await QueueNotice(
                    revisionRecipients,
                    "Please verify this revision - DocuCore",
                    "<p>Hello,</p>" +
                    "<p>A new revision was uploaded and is waiting for your verification.</p>" +
                    revisionLines +
                    "<p>Sign in to DocuCore, open My documents, then Pending verification.</p>");
                await NotifyRole(
                    2,
                    "Please approve this revision - DocuCore",
                    "<p>Hello,</p>" +
                    "<p>A new revision was submitted and is waiting for your approval.</p>" +
                    revisionLines +
                    "<p>Sign in to DocuCore and open Pending approval.</p>");

                await AuditLogWriter.Write(
                    _context,
                    User,
                    "Revision uploaded",
                    $"{document.DocumentName} ({document.DocumentCode}) Rev {revision.RevisionNumber}");

                return Ok(new
                {
                    message = "New revision created successfully.",
                    revisionId = revision.RevisionId,
                    documentId = revision.DocumentId,
                    revisionNumber = revision.RevisionNumber,
                    fileId = revision.FileId,
                    status = revision.Status
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Error creating revision.",
                    error = ex.Message
                });
            }
        }

        // PUT ***************************************************************************

        [HttpPut("{id}/submit")]
        public async Task<IActionResult> SubmitDocument(int id, [FromBody] SubmitDocumentRequest? request)
        {
            int userId = GetUserId();

            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });

            var document = await _context.Documents
                .FirstOrDefaultAsync(d => d.DocumentId == id);

            if (document == null)
                return NotFound(new { message = "Document not found." });

            if (document.OwnerId != userId)
                return StatusCode(403, new
                {
                    message = "Only the user who created this document can submit it."
                });

            if (document.Status != "Upload")
                return BadRequest(new
                {
                    message = "Upload a file before submitting."
                });

            // Get latest revision
            var revision = await _context.DocumentRevisions
                .Where(r => r.DocumentId == id)
                .OrderByDescending(r => r.RevisionId)
                .FirstOrDefaultAsync();

            if (revision == null)
                return BadRequest(new
                {
                    message = "Document revision not found."
                });

            var recipientIds = (request?.RecipientIds ?? new List<int>())
                .Where(recipientId => recipientId > 0 && recipientId != userId)
                .Distinct()
                .ToList();
            if (recipientIds.Count > 0)
            {
                var people = await _context.Users
                    .Where(user => recipientIds.Contains(user.UserId))
                    .Select(user => new { user.UserId, user.UserType })
                    .ToListAsync();
                if (people.Count != recipientIds.Count)
                    return BadRequest(new { message = "One of the selected users was not found." });

                foreach (var person in people)
                {
                    bool matches = document.DocumentSourceId == 3 ||
                        (document.DocumentSourceId == 2 && !person.UserType) ||
                        (document.DocumentSourceId == 1 && person.UserType);
                    if (!matches)
                        return BadRequest(new { message = "A selected user does not match this document source." });
                }
            }

            // Update both statuses. Sample verification reviews are only needed
            // before submit. Revision remarks saved after publish stay.
            document.Status = "Submitted";
            revision.Status = "Submitted";

            var existingShares = await _context.Shares
                .Where(share => share.DocumentId == id)
                .ToListAsync();
            var userShares = existingShares
                .Where(share => share.SharedWithUserId.HasValue)
                .ToList();
            if (request?.ReplaceShareList == true)
            {
                var keep = recipientIds.ToHashSet();
                foreach (var share in userShares)
                {
                    if (!keep.Contains(share.SharedWithUserId!.Value))
                        _context.Shares.Remove(share);
                }
            }

            var alreadyShared = userShares
                .Where(share => share.SharedWithUserId.HasValue)
                .Select(share => share.SharedWithUserId!.Value)
                .ToHashSet();
            if (request?.ReplaceShareList == true)
                alreadyShared.IntersectWith(recipientIds);
            foreach (var recipientId in recipientIds)
            {
                if (!alreadyShared.Add(recipientId)) continue;
                _context.Shares.Add(new Share
                {
                    DocumentId = id,
                    SharedBy = userId,
                    SharedWithUserId = recipientId,
                    CanView = true,
                    CanDownload = true,
                    SharedAt = DateTime.UtcNow,
                    IsActive = false
                });
            }

            var sampleReviews = await _context.DocumentReviews
                .Where(review => review.DocumentId == id)
                .ToListAsync();
            _context.DocumentReviews.RemoveRange(sampleReviews);

            await _context.SaveChangesAsync();

            await NotifyRole(
                2,
                "Please approve this document - DocuCore",
                "<p>Hello,</p>" +
                "<p>A document was submitted and is waiting for your approval.</p>" +
                DocumentLines(document.DocumentName, document.DocumentCode, revision.RevisionNumber) +
                "<p>Sign in to DocuCore and open Pending approval.</p>");

            await AuditLogWriter.Write(
                _context,
                User,
                "Document submitted",
                $"{document.DocumentName} ({document.DocumentCode}) Rev {revision.RevisionNumber}");

            return Ok(new
            {
                message = "Document submitted successfully.",
                documentId = document.DocumentId,
                revisionId = revision.RevisionId,
                revisionNumber = revision.RevisionNumber,
                documentStatus = document.Status,
                revisionStatus = revision.Status
            });
        }

        [HttpDelete("{id}/submit-recipient/{recipientId}")]
        public async Task<IActionResult> RemoveSubmitRecipient(int id, int recipientId)
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });

            if (await GetRoleId(userId) != 2)
                return StatusCode(403, new { message = "Only Admin can change the share list." });

            var document = await _context.Documents
                .FirstOrDefaultAsync(d => d.DocumentId == id);
            if (document == null)
                return NotFound(new { message = "Document not found." });
            if (!string.Equals(document.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = "Share users can only be removed before approval." });

            var share = await _context.Shares.FirstOrDefaultAsync(s =>
                s.DocumentId == id &&
                s.SharedWithUserId == recipientId);
            if (share == null)
                return NotFound(new { message = "That user is not on the share list." });

            _context.Shares.Remove(share);
            await _context.SaveChangesAsync();
            return Ok(new { message = "User removed from the share list." });
        }

        [HttpPut("update-document/{id}")]
        public async Task<IActionResult> UpdateDocument(int id, [FromBody] UpdateDocumentRequest request)
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });

            if (request == null ||
                string.IsNullOrWhiteSpace(request.DocumentName) ||
                string.IsNullOrWhiteSpace(request.DocumentCode))
                return BadRequest(new { message = "Document name and document code are required." });

            if (request.DocumentSourceId is < 1 or > 3)
                return BadRequest(new { message = "Select a document source." });

            var document = await _context.Documents
                .FirstOrDefaultAsync(d => d.DocumentId == id);

            if (document == null)
                return NotFound(new { message = "Document not found." });

            if (document.OwnerId != userId)
                return StatusCode(403, new
                {
                    message = "Only the user who created this document can edit it."
                });

            if (IsClosedDocumentStatus(document.Status))
                return BadRequest(new
                {
                    message = "Approved and published documents cannot be edited."
                });

            string code = request.DocumentCode.Trim();
            string? psCode = string.IsNullOrWhiteSpace(request.PsCode)
                ? null
                : request.PsCode.Trim();

            bool codeExists = await _context.Documents.AnyAsync(d =>
                d.DocumentId != id && d.DocumentCode == code);
            if (codeExists)
                return BadRequest(new { message = "Document code already exists." });

            if (psCode != null)
            {
                bool psExists = await _context.Documents.AnyAsync(d =>
                    d.DocumentId != id && d.PsCode == psCode);
                if (psExists)
                    return BadRequest(new { message = "PS code already exists." });
            }

            bool deptExists = await _context.Departments
                .AnyAsync(d => d.DeptId == request.DeptId);
            if (!deptExists)
                return BadRequest(new { message = "Department not found." });

            bool typeExists = await _context.DocumentTypes
                .AnyAsync(t => t.DocTypeId == request.DocumentTypeId);
            if (!typeExists)
                return BadRequest(new { message = "Document type not found." });

            var recipientIds = (request.RecipientIds ?? new List<int>())
                .Where(recipientId => recipientId > 0)
                .Distinct()
                .ToList();
            if (recipientIds.Count > 0)
            {
                int found = await _context.Users
                    .CountAsync(u => recipientIds.Contains(u.UserId));
                if (found != recipientIds.Count)
                    return BadRequest(new { message = "One or more recipients are invalid." });
            }

            document.DocumentName = request.DocumentName.Trim();
            document.DocumentCode = code;
            document.PsCode = psCode;
            document.Description = request.Description?.Trim();
            document.DocumentSourceId = request.DocumentSourceId;
            document.DeptId = request.DeptId;
            document.DocumentTypeId = request.DocumentTypeId;
            document.EffectiveDate = request.EffectiveDate;
            document.UpdatedAt = DateTime.Now;

            if (request.FolderId.HasValue)
            {
                bool folderExists = await _context.Folders
                    .AnyAsync(f => f.FolderId == request.FolderId.Value);
                if (!folderExists)
                    return BadRequest(new { message = "Folder not found." });

                document.FolderId = request.FolderId;
                var storedFiles = await _context.DocumentFiles
                    .Where(f => f.DocumentId == id)
                    .ToListAsync();
                foreach (var stored in storedFiles)
                    stored.FolderId = request.FolderId;
            }

            var userShares = await _context.Shares
                .Where(s =>
                    s.DocumentId == id &&
                    s.SharedWithUserId != null &&
                    (s.RecipientEmail == null || s.RecipientEmail == ""))
                .ToListAsync();
            _context.Shares.RemoveRange(userShares);

            foreach (var recipientId in recipientIds)
            {
                _context.Shares.Add(new Share
                {
                    DocumentId = id,
                    FolderId = null,
                    SharedBy = userId,
                    SharedWithUserId = recipientId,
                    CanView = true,
                    CanDownload = false,
                    SharedAt = DateTime.Now,
                    ExpiresAt = null,
                    IsActive = true
                });
            }

            await _context.SaveChangesAsync();
            await AuditLogWriter.Write(
                _context,
                User,
                "Document edited",
                $"{document.DocumentName} ({document.DocumentCode})");

            return Ok(new
            {
                message = "Document updated.",
                documentId = document.DocumentId
            });
        }

        [HttpPost("replace-document-file")]
        public async Task<IActionResult> ReplaceDocumentFile([FromForm] UploadDocumentFileRequest request)
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });

            if (request.File == null || request.File.Length == 0)
                return BadRequest(new { message = "Please select a file." });

            var document = await _context.Documents
                .FirstOrDefaultAsync(d => d.DocumentId == request.DocumentId);
            if (document == null)
                return NotFound(new { message = "Document not found." });

            if (document.OwnerId != userId)
                return StatusCode(403, new
                {
                    message = "Only the user who created this document can change its file."
                });

            if (IsClosedDocumentStatus(document.Status))
                return BadRequest(new
                {
                    message = "Approved and published documents cannot be edited."
                });

            string extension = Path.GetExtension(request.File.FileName);
            string uniqueName = Guid.NewGuid().ToString("N") + extension;
            string storageKey = $"documents/{document.DocumentId}/00/{uniqueName}";
            string storageRoot = Path.Combine(_environment.ContentRootPath, "DocuCoreStorage");
            string fullPath = Path.Combine(
                storageRoot,
                storageKey.Replace("/", Path.DirectorySeparatorChar.ToString()));
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

            try
            {
                await using (var stream = new FileStream(fullPath, FileMode.Create))
                {
                    await request.File.CopyToAsync(stream);
                }

                var revision = await _context.DocumentRevisions
                    .Where(r => r.DocumentId == document.DocumentId)
                    .OrderByDescending(r => r.RevisionId)
                    .FirstOrDefaultAsync();

                string? oldKey = null;
                if (revision == null)
                {
                    var documentFile = new DocumentFile
                    {
                        DocumentId = document.DocumentId,
                        FolderId = document.FolderId,
                        FileName = Path.GetFileName(request.File.FileName),
                        StorageKey = storageKey,
                        ContentType = extension.ToLowerInvariant(),
                        FileSize = request.File.Length,
                        UploadedBy = userId,
                        UploadedAt = DateTime.Now
                    };
                    _context.DocumentFiles.Add(documentFile);
                    await _context.SaveChangesAsync();

                    _context.DocumentRevisions.Add(new DocumentRevision
                    {
                        DocumentId = document.DocumentId,
                        FileId = documentFile.FileId,
                        RevisionNumber = "00",
                        RevisionDescription = "Initial revision",
                        Status = document.Status == "Draft" ? "Upload" : document.Status,
                        CreatedBy = userId,
                        CreatedAt = DateTime.Now
                    });
                    if (document.Status == "Draft") document.Status = "Upload";
                }
                else
                {
                    var documentFile = await _context.DocumentFiles
                        .FirstOrDefaultAsync(f => f.FileId == revision.FileId);
                    if (documentFile == null)
                    {
                        documentFile = new DocumentFile
                        {
                            DocumentId = document.DocumentId,
                            FolderId = document.FolderId,
                            FileName = Path.GetFileName(request.File.FileName),
                            StorageKey = storageKey,
                            ContentType = extension.ToLowerInvariant(),
                            FileSize = request.File.Length,
                            UploadedBy = userId,
                            UploadedAt = DateTime.Now
                        };
                        _context.DocumentFiles.Add(documentFile);
                    }
                    else
                    {
                        oldKey = documentFile.StorageKey;
                    }

                    documentFile.FolderId = document.FolderId;
                    documentFile.FileName = Path.GetFileName(request.File.FileName);
                    documentFile.StorageKey = storageKey;
                    documentFile.ContentType = extension.ToLowerInvariant();
                    documentFile.FileSize = request.File.Length;
                    documentFile.UploadedBy = userId;
                    documentFile.UploadedAt = DateTime.Now;
                    await _context.SaveChangesAsync();
                    revision.FileId = documentFile.FileId;
                }

                document.UpdatedAt = DateTime.Now;
                string? emailNotice = null;
                bool askAgain = string.Equals(document.Status, "Upload", StringComparison.OrdinalIgnoreCase);
                if (askAgain)
                {
                    var sampleReviews = await _context.DocumentReviews
                        .Where(review => review.DocumentId == document.DocumentId)
                        .ToListAsync();
                    _context.DocumentReviews.RemoveRange(sampleReviews);

                    var recipientIds = await _context.Shares.AsNoTracking()
                        .Where(share =>
                            share.IsActive &&
                            share.CanView &&
                            share.DocumentId == document.DocumentId &&
                            share.SharedWithUserId.HasValue &&
                            (!share.ExpiresAt.HasValue || share.ExpiresAt > DateTime.UtcNow))
                        .Select(share => share.SharedWithUserId!.Value)
                        .Distinct()
                        .ToListAsync();
                    await _context.SaveChangesAsync();

                    if (recipientIds.Count > 0 && System.IO.File.Exists(fullPath))
                    {
                        emailNotice = await EmailFileToRecipients(
                            recipientIds,
                            document.DocumentName,
                            document.DocumentCode,
                            corrected: true);
                    }
                }
                else
                {
                    await _context.SaveChangesAsync();
                }

                if (!string.IsNullOrWhiteSpace(oldKey) &&
                    oldKey != storageKey &&
                    TryGetStoredFile(oldKey, out string oldPath))
                {
                    try { System.IO.File.Delete(oldPath); } catch { }
                }

                return Ok(new
                {
                    message = emailNotice ?? (askAgain
                        ? "File updated. The selected users can verify it again."
                        : "File updated."),
                    documentId = document.DocumentId
                });
            }
            catch (Exception ex)
            {
                if (System.IO.File.Exists(fullPath))
                {
                    try { System.IO.File.Delete(fullPath); } catch { }
                }
                return StatusCode(500, new
                {
                    message = "Could not replace the file.",
                    error = ex.Message
                });
            }
        }

        [HttpDelete("delete-document/{id}")]
        public async Task<IActionResult> DeleteDocument(int id)
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });

            var document = await _context.Documents
                .FirstOrDefaultAsync(d => d.DocumentId == id);

            if (document == null)
                return NotFound(new { message = "Document not found." });

            if (document.OwnerId != userId)
                return StatusCode(403, new
                {
                    message = "Only the user who created this document can reject it."
                });

            if (IsClosedDocumentStatus(document.Status))
                return BadRequest(new
                {
                    message = "Approved and published documents cannot be rejected."
                });

            var reviews = await _context.DocumentReviews
                .Where(r => r.DocumentId == id)
                .ToListAsync();
            var shares = await _context.Shares
                .Where(s => s.DocumentId == id)
                .ToListAsync();
            var revisions = await _context.DocumentRevisions
                .Where(r => r.DocumentId == id)
                .ToListAsync();
            var files = await _context.DocumentFiles
                .Where(f => f.DocumentId == id)
                .ToListAsync();
            var storageKeys = files.Select(f => f.StorageKey).ToList();
            var shareIds = shares.Select(s => s.ShareId).ToList();

            await using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                document.CurrentPublishedRevisionId = null;
                await _context.SaveChangesAsync();

                _context.DocumentReviews.RemoveRange(reviews);
                await _context.SaveChangesAsync();

                _context.Shares.RemoveRange(shares);
                await _context.SaveChangesAsync();

                _context.DocumentRevisions.RemoveRange(revisions);
                await _context.SaveChangesAsync();

                _context.DocumentFiles.RemoveRange(files);
                await _context.SaveChangesAsync();

                _context.Documents.Remove(document);
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                return StatusCode(500, new
                {
                    message = "Could not reject the document.",
                    error = ex.Message
                });
            }

            foreach (var key in storageKeys)
            {
                if (TryGetStoredFile(key, out string fullPath))
                {
                    try { System.IO.File.Delete(fullPath); } catch { }
                }
            }

            string storageRoot = Path.GetFullPath(
                Path.Combine(_environment.ContentRootPath, "DocuCoreStorage"));
            string docFolder = Path.Combine(storageRoot, "documents", id.ToString());
            if (Directory.Exists(docFolder))
            {
                try { Directory.Delete(docFolder, true); } catch { }
            }

            foreach (var shareId in shareIds)
            {
                string zip = ShareZipPath(shareId);
                if (System.IO.File.Exists(zip))
                {
                    try { System.IO.File.Delete(zip); } catch { }
                }
            }

            await AuditLogWriter.Write(
                _context,
                User,
                "Document deleted",
                $"{document.DocumentName} ({document.DocumentCode})");

            return Ok(new
            {
                message = "Document rejected and deleted.",
                documentId = id
            });
        }

        private static bool IsClosedDocumentStatus(string? status)
        {
            string value = (status ?? "").Trim();
            return value.Equals("Approved", StringComparison.OrdinalIgnoreCase)
                || value.Equals("Published", StringComparison.OrdinalIgnoreCase);
        }

        [HttpPut("{id}/approve")]
        public async Task<IActionResult> ApproveDocument(int id)
        {
            int userId = GetUserId();

            if (userId == 0)
                return Unauthorized();

            int roleId = await GetRoleId(userId);

            if (roleId != 2)
                return StatusCode(403, new
                {
                    message = "Only Admin can approve documents."
                });

            bool allowed = await HasPermission(userId, "Approve");

            if (!allowed)
                return StatusCode(403, new
                {
                    message = "You don't have approve permission."
                });

            var document = await _context.Documents
                .FirstOrDefaultAsync(d => d.DocumentId == id);

            if (document == null)
                return NotFound(new { message = "Document not found." });

            if (document.Status != "Submitted")
                return BadRequest(new
                {
                    message = "Only submitted documents can be approved."
                });

            var revision = await _context.DocumentRevisions
                .Where(r =>
                    r.DocumentId == id &&
                    r.Status == "Submitted")
                .OrderByDescending(r => r.RevisionId)
                .FirstOrDefaultAsync();

            if (revision == null)
                return NotFound(new
                {
                    message = "Submitted revision not found."
                });

            // Update document
            document.Status = "Approved";

            // Update revision
            revision.Status = "Approved";
            revision.ApprovedBy = userId;
            revision.ApprovedAt = DateTime.UtcNow;

            var pendingShares = await _context.Shares
                .Where(share => share.DocumentId == id && !share.IsActive)
                .ToListAsync();
            foreach (var share in pendingShares)
                share.IsActive = true;

            await _context.SaveChangesAsync();

            await NotifyRole(
                1,
                "Please publish this document - DocuCore",
                "<p>Hello,</p>" +
                "<p>A document was approved and is waiting for you to publish it.</p>" +
                DocumentLines(document.DocumentName, document.DocumentCode, revision.RevisionNumber) +
                "<p>Sign in to DocuCore and open documents waiting to be published.</p>");

            await AuditLogWriter.Write(
                _context,
                User,
                "Document approved",
                $"{document.DocumentName} ({document.DocumentCode}) Rev {revision.RevisionNumber}");

            return Ok(new
            {
                message = "Document approved successfully.",
                documentId = document.DocumentId,
                revisionId = revision.RevisionId,
                revisionNumber = revision.RevisionNumber,
                status = document.Status,
                revisionStatus = revision.Status,
                approvedBy = revision.ApprovedBy,
                approvedAt = revision.ApprovedAt
            });
        }

        [HttpPut("{id}/publish")]
        public async Task<IActionResult> PublishDocument(int id)
        {
            int userId = GetUserId();

            if (userId == 0)
                return Unauthorized();

            int roleId = await GetRoleId(userId);

            if (roleId != 1)
                return StatusCode(403, new
                {
                    message = "Only MT can publish documents."
                });

            bool allowed = await HasPermission(userId, "Publish");

            if (!allowed)
                return StatusCode(403, new
                {
                    message = "You don't have publish permission."
                });

            var document = await _context.Documents
                .FirstOrDefaultAsync(d => d.DocumentId == id);

            if (document == null)
                return NotFound(new { message = "Document not found." });

            if (document.Status != "Approved")
                return BadRequest(new
                {
                    message = "Only approved documents can be published."
                });

            var revision = await _context.DocumentRevisions
                .Where(r =>
                    r.DocumentId == id &&
                    r.Status == "Approved")
                .OrderByDescending(r => r.RevisionId)
                .FirstOrDefaultAsync();

            if (revision == null)
                return NotFound(new
                {
                    message = "Approved revision not found."
                });

            var previousRevisions = await _context.DocumentRevisions
                .Where(item =>
                    item.DocumentId == id &&
                    item.Status == "Published" &&
                    item.RevisionId != revision.RevisionId)
                .ToListAsync();
            foreach (var oldRevision in previousRevisions)
                oldRevision.Status = "Superseded";

            // Update document
            document.Status = "Published";
            document.CurrentPublishedRevisionId = revision.RevisionId;
            document.UpdatedAt = DateTime.UtcNow;

            // Update revision
            revision.Status = "Published";
            revision.PublishedBy = userId;
            revision.PublishedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            await NotifyPublished(document, revision.RevisionNumber);
            await AuditLogWriter.Write(
                _context,
                User,
                "Document published",
                $"{document.DocumentName} ({document.DocumentCode}) Rev {revision.RevisionNumber}");

            return Ok(new
            {
                message = "Document published successfully.",
                documentId = document.DocumentId,
                revisionId = revision.RevisionId,
                revisionNumber = revision.RevisionNumber,
                status = document.Status,
                revisionStatus = revision.Status,
                publishedBy = revision.PublishedBy,
                publishedAt = revision.PublishedAt
            });
        }

        [HttpPut("approve/{revisionId}")]
        public async Task<IActionResult> ApproveRevision(int revisionId)
        {
            try
            {
                var userIdValue = User.FindFirst("UserId")?.Value
                    ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

                if (!int.TryParse(userIdValue, out int userId))
                    return Unauthorized(new
                    {
                        message = "Invalid user session."
                    });

                int roleId = await GetRoleId(userId);
                if (roleId != 2)
                    return StatusCode(403, new
                    {
                        message = "Only Admin can approve revisions."
                    });

                bool allowed = await HasPermission(userId, "Approve");
                if (!allowed)
                    return StatusCode(403, new
                    {
                        message = "You don't have approve permission."
                    });

                var revision = await _context.DocumentRevisions
                    .FirstOrDefaultAsync(r => r.RevisionId == revisionId);

                if (revision == null)
                    return NotFound(new
                    {
                        message = "Revision not found."
                    });

                if (revision.Status != "Submitted")
                    return BadRequest(new
                    {
                        message = "Only submitted revisions can be approved."
                    });

                revision.Status = "Approved";
                revision.ApprovedBy = userId;
                revision.ApprovedAt = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                var approvedDocument = await _context.Documents.AsNoTracking()
                    .Where(item => item.DocumentId == revision.DocumentId)
                    .Select(item => new { item.DocumentName, item.DocumentCode })
                    .FirstOrDefaultAsync();
                if (approvedDocument != null)
                {
                    await NotifyRole(
                        1,
                        "Please publish this revision - DocuCore",
                        "<p>Hello,</p>" +
                        "<p>A revision was approved and is waiting for you to publish it.</p>" +
                        DocumentLines(
                            approvedDocument.DocumentName,
                            approvedDocument.DocumentCode,
                            revision.RevisionNumber) +
                        "<p>Sign in to DocuCore and open documents waiting to be published.</p>");
                }

                await AuditLogWriter.Write(
                    _context,
                    User,
                    "Revision approved",
                    $"{approvedDocument?.DocumentName ?? "Document"} Rev {revision.RevisionNumber}");

                return Ok(new
                {
                    message = "Revision approved successfully.",
                    revisionId = revision.RevisionId,
                    revisionNumber = revision.RevisionNumber,
                    status = revision.Status,
                    approvedBy = userId,
                    approvedAt = revision.ApprovedAt
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Error approving revision.",
                    error = ex.Message
                });
            }
        }

        [HttpPut("publish/{revisionId}")]
        public async Task<IActionResult> PublishRevision(int revisionId)
        {
            using var transaction = await _context.Database
                .BeginTransactionAsync();

            try
            {
                var userIdValue = User.FindFirst("UserId")?.Value
                    ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

                if (!int.TryParse(userIdValue, out int userId))
                    return Unauthorized(new
                    {
                        message = "Invalid user session."
                    });

                int roleId = await GetRoleId(userId);
                if (roleId != 1)
                    return StatusCode(403, new
                    {
                        message = "Only MT can publish revisions."
                    });

                bool allowed = await HasPermission(userId, "Publish");
                if (!allowed)
                    return StatusCode(403, new
                    {
                        message = "You don't have publish permission."
                    });

                var revision = await _context.DocumentRevisions
                    .FirstOrDefaultAsync(r => r.RevisionId == revisionId);

                if (revision == null)
                    return NotFound(new
                    {
                        message = "Revision not found."
                    });

                if (revision.Status != "Approved")
                    return BadRequest(new
                    {
                        message = "Only approved revisions can be published."
                    });

                var document = await _context.Documents
                    .FirstOrDefaultAsync(d =>
                        d.DocumentId == revision.DocumentId);

                if (document == null)
                    return NotFound(new
                    {
                        message = "Document not found."
                    });

                // Get previous published revision
                var previousRevisions = await _context.DocumentRevisions
                    .Where(r =>
                        r.DocumentId == revision.DocumentId &&
                        r.Status == "Published")
                    .ToListAsync();

                // Mark previous revisions as superseded
                foreach (var oldRevision in previousRevisions)
                {
                    oldRevision.Status = "Superseded";
                }

                // Publish new revision
                revision.Status = "Published";
                revision.PublishedBy = userId;
                revision.PublishedAt = DateTime.UtcNow;

                // Update current published revision
                document.CurrentPublishedRevisionId = revision.RevisionId;
                document.UpdatedAt = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                await transaction.CommitAsync();

                await NotifyPublished(document, revision.RevisionNumber);
                await AuditLogWriter.Write(
                    _context,
                    User,
                    "Revision published",
                    $"{document.DocumentName} ({document.DocumentCode}) Rev {revision.RevisionNumber}");

                return Ok(new
                {
                    message = "Revision published successfully.",
                    revisionId = revision.RevisionId,
                    revisionNumber = revision.RevisionNumber,
                    status = revision.Status,
                    supersededRevisions = previousRevisions
                        .Select(r => r.RevisionNumber)
                        .ToList()
                });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();

                return StatusCode(500, new
                {
                    message = "Error publishing revision.",
                    error = ex.Message
                });
            }
        }
    
        // DELETE *******************************************************************

        [HttpDelete("delete-folder/{folderId}")]
        public async Task<IActionResult> DeleteFolder(int folderId)
        {
            // Check whether folder exists
            var folder = await _context.Folders
                .FirstOrDefaultAsync(f => f.FolderId == folderId);

            if (folder == null)
                return NotFound("Folder not found.");

            int signedIn = GetUserId();
            int roleId = await GetRoleId(signedIn);
            if (folder.CreatedBy != signedIn && roleId != 1 && roleId != 2)
                return StatusCode(403, new { message = "You can only delete a folder you created." });

            // Check whether the folder contains subfolders
            bool hasSubFolders = await _context.Folders
                .AnyAsync(f => f.ParentFolderId == folderId);

            if (hasSubFolders)
                return BadRequest("Cannot delete this folder because it contains subfolders.");

            // Check whether the folder contains documents
            bool hasDocuments = await _context.Documents
                .AnyAsync(d => d.FolderId == folderId);

            if (hasDocuments)
                return BadRequest("Cannot delete this folder because it contains documents.");

            // Check whether the folder contains uploaded files
            bool hasFiles = await _context.DocumentFiles
                .AnyAsync(f => f.FolderId == folderId);

            if (hasFiles)
                return BadRequest("Cannot delete this folder because it contains files.");

            // Delete empty folder
            _context.Folders.Remove(folder);
            await _context.SaveChangesAsync();
            await AuditLogWriter.Write(_context, User, "Folder deleted", folder.FolderName);

            return Ok(new
            {
                message = "Folder deleted successfully.",
                folderId = folderId
            });
        }


        //--------------------------------------------------------------------------

        private async Task<bool> IsExternalUser(int userId)
        {
            var user = await _context.Users.AsNoTracking()
                .FirstOrDefaultAsync(item => item.UserId == userId);
            return user != null && !user.UserType && user.RoleId != 1 && user.RoleId != 2;
        }

        private async Task<HashSet<int>> SharedFolderTree(int userId)
        {
            var shared = await _context.Shares.AsNoTracking()
                .Where(share =>
                    share.IsActive &&
                    share.SharedWithUserId == userId &&
                    share.FolderId.HasValue &&
                    share.CanView &&
                    (!share.ExpiresAt.HasValue || share.ExpiresAt > DateTime.UtcNow))
                .Select(share => share.FolderId!.Value)
                .ToListAsync();

            var folders = await _context.Folders.AsNoTracking()
                .Select(folder => new { folder.FolderId, folder.ParentFolderId })
                .ToListAsync();

            var allowed = new HashSet<int>(shared);
            var grew = true;
            while (grew)
            {
                grew = false;
                foreach (var folder in folders)
                {
                    if (folder.ParentFolderId.HasValue &&
                        allowed.Contains(folder.ParentFolderId.Value) &&
                        allowed.Add(folder.FolderId))
                    {
                        grew = true;
                    }
                }
            }

            return allowed;
        }

        private async Task<bool> CanSeeRevisions(int userId, int ownerId)
        {
            if (userId == 0) return false;
            if (userId == ownerId) return true;
            int roleId = await GetRoleId(userId);
            return roleId is 1 or 2;
        }

        private async Task<HashSet<int>> PromoteReadyRevisions()
        {
            var submitted = await _context.DocumentRevisions
                .Where(revision => revision.Status == "Submitted")
                .Select(revision => new { revision.DocumentId, revision.RevisionId })
                .ToListAsync();
            var latest = submitted
                .GroupBy(item => item.DocumentId)
                .Select(group => group.OrderByDescending(item => item.RevisionId).First())
                .ToList();
            var ready = new HashSet<int>();
            if (latest.Count == 0) return ready;

            var documentIds = latest.Select(item => item.DocumentId).ToList();
            var revisionIds = latest.Select(item => item.RevisionId).ToList();
            var documents = await _context.Documents
                .Where(document => documentIds.Contains(document.DocumentId))
                .ToListAsync();
            var shares = await _context.Shares.AsNoTracking()
                .Where(share =>
                    share.IsActive &&
                    share.CanView &&
                    share.DocumentId.HasValue &&
                    documentIds.Contains(share.DocumentId.Value) &&
                    share.SharedWithUserId.HasValue &&
                    (!share.ExpiresAt.HasValue || share.ExpiresAt > DateTime.UtcNow))
                .Select(share => new
                {
                    DocumentId = share.DocumentId!.Value,
                    UserId = share.SharedWithUserId!.Value
                })
                .ToListAsync();
            var reviews = await _context.DocumentReviews.AsNoTracking()
                .Where(review =>
                    documentIds.Contains(review.DocumentId) &&
                    review.RevisionId.HasValue &&
                    revisionIds.Contains(review.RevisionId.Value))
                .Select(review => new { review.DocumentId, review.RevisionId, review.UserId })
                .ToListAsync();
            var changed = false;
            foreach (var item in latest)
            {
                var document = documents.FirstOrDefault(entry => entry.DocumentId == item.DocumentId);
                if (document == null) continue;
                if (string.Equals(document.Status, "Upload", StringComparison.OrdinalIgnoreCase))
                    continue;
                var recipients = shares
                    .Where(share => share.DocumentId == item.DocumentId)
                    .Select(share => share.UserId)
                    .Distinct()
                    .ToList();
                var reviewed = reviews
                    .Where(review =>
                        review.DocumentId == item.DocumentId &&
                        review.RevisionId == item.RevisionId)
                    .Select(review => review.UserId)
                    .ToHashSet();
                if (recipients.Any(id => !reviewed.Contains(id))) continue;
                ready.Add(item.DocumentId);
                if (string.Equals(document.Status, "Submitted", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(document.Status, "Approved", StringComparison.OrdinalIgnoreCase))
                    continue;
                document.Status = "Submitted";
                document.UpdatedAt = DateTime.UtcNow;
                changed = true;
            }
            if (changed) await _context.SaveChangesAsync();
            return ready;
        }

        private async Task<bool> CanReviewDocument(int userId, Document document)
        {
            if (userId == 0 || document.OwnerId == userId) return false;
            string status = (document.Status ?? "").Trim();
            bool open = status.Equals("Upload", StringComparison.OrdinalIgnoreCase);
            string? latestStatus = await _context.DocumentRevisions.AsNoTracking()
                .Where(revision => revision.DocumentId == document.DocumentId)
                .OrderByDescending(revision => revision.RevisionId)
                .Select(revision => revision.Status)
                .FirstOrDefaultAsync();
            bool waitingRevision = string.Equals(
                latestStatus, "Submitted", StringComparison.OrdinalIgnoreCase);
            if (!open && !waitingRevision) return false;

            var folderIds = new HashSet<int>();
            if (document.FolderId.HasValue)
            {
                var folders = await _context.Folders.AsNoTracking()
                    .Select(folder => new { folder.FolderId, folder.ParentFolderId })
                    .ToListAsync();
                int? current = document.FolderId;
                while (current.HasValue && folderIds.Add(current.Value))
                {
                    current = folders
                        .FirstOrDefault(folder => folder.FolderId == current.Value)
                        ?.ParentFolderId;
                }
            }

            return await _context.Shares.AnyAsync(share =>
                share.IsActive &&
                share.SharedWithUserId == userId &&
                share.CanView &&
                (!share.ExpiresAt.HasValue || share.ExpiresAt > DateTime.UtcNow) &&
                (share.DocumentId == document.DocumentId ||
                 (share.FolderId.HasValue && folderIds.Contains(share.FolderId.Value))));
        }

        private sealed record AckRemark(string Text, DateTime At);

        private async Task<Dictionary<string, AckRemark>> RemarkTextByUser(List<int> documentIds)
        {
            var map = new Dictionary<string, AckRemark>();
            if (documentIds.Count == 0) return map;
            var remarks = await _context.DocumentReviews.AsNoTracking()
                .Where(review =>
                    documentIds.Contains(review.DocumentId) &&
                    review.Status == "Remark")
                .OrderByDescending(review => review.ReviewId)
                .Select(review => new
                {
                    review.DocumentId,
                    review.RevisionId,
                    review.UserId,
                    review.ReviewText,
                    review.CreatedAt,
                    review.UpdatedAt
                })
                .ToListAsync();
            foreach (var item in remarks)
            {
                var key = $"{item.DocumentId}:{item.RevisionId}:{item.UserId}";
                if (!map.ContainsKey(key))
                    map[key] = new AckRemark(item.ReviewText ?? "", item.UpdatedAt ?? item.CreatedAt);
            }
            return map;
        }

        [HttpGet("published-documents")]
        public async Task<IActionResult> GetPublishedDocuments()
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });

            var documents = await _context.Documents.AsNoTracking()
                .Where(document =>
                    document.OwnerId == userId &&
                    (document.Status == "Published" ||
                     document.CurrentPublishedRevisionId != null))
                .OrderByDescending(document => document.UpdatedAt)
                .Select(document => new
                {
                    document.DocumentId,
                    document.DocumentName,
                    document.DocumentCode,
                    revisionId = document.CurrentPublishedRevisionId,
                    revisionNumber = _context.DocumentRevisions
                        .Where(revision =>
                            document.CurrentPublishedRevisionId.HasValue &&
                            revision.RevisionId == document.CurrentPublishedRevisionId)
                        .Select(revision => revision.RevisionNumber)
                        .FirstOrDefault()
                })
                .ToListAsync();

            var published = documents.Where(document => document.revisionId != null).ToList();
            var documentIds = published.Select(document => document.DocumentId).ToList();
            var shareRows = documentIds.Count == 0
                ? new List<(int DocumentId, int UserId, string UserName)>()
                : (await (
                    from share in _context.Shares.AsNoTracking()
                    join user in _context.Users.AsNoTracking()
                        on share.SharedWithUserId equals user.UserId
                    where share.DocumentId.HasValue &&
                          documentIds.Contains(share.DocumentId.Value) &&
                          share.SharedWithUserId.HasValue &&
                          share.IsActive &&
                          share.CanView
                    select new
                    {
                        DocumentId = share.DocumentId!.Value,
                        user.UserId,
                        user.UName
                    }).ToListAsync())
                    .Select(item => (
                        DocumentId: item.DocumentId,
                        UserId: item.UserId,
                        UserName: item.UName ?? ""))
                    .ToList();
            var remarksByUser = await RemarkTextByUser(documentIds);

            return Ok(published.Select(document => new
            {
                document.DocumentId,
                document.DocumentName,
                document.DocumentCode,
                document.revisionId,
                document.revisionNumber,
                shareUsers = shareRows
                    .Where(share => share.DocumentId == document.DocumentId)
                    .GroupBy(share => share.UserId)
                    .Select(group => group.First())
                    .Select(share => new
                    {
                        userId = share.UserId,
                        userName = share.UserName,
                        remarkIssued = document.revisionId is int publishedRevision &&
                            remarksByUser.ContainsKey($"{document.DocumentId}:{publishedRevision}:{share.UserId}"),
                        remarkText = document.revisionId is int publishedRevisionId &&
                            remarksByUser.TryGetValue($"{document.DocumentId}:{publishedRevisionId}:{share.UserId}", out var text)
                            ? text.Text
                            : "",
                        remarkAt = document.revisionId is int notedRevisionId &&
                            remarksByUser.TryGetValue($"{document.DocumentId}:{notedRevisionId}:{share.UserId}", out var noted)
                            ? noted.At
                            : (DateTime?)null
                    })
            }));
        }

        static string AckSourceName(int id) => id switch
        {
            1 => "Internal",
            2 => "External",
            3 => "Both",
            _ => ""
        };

        [HttpGet("acknowledgements")]
        public async Task<IActionResult> GetAcknowledgements()
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });

            bool seeAll = await CanSeeCompanyAcks(userId);
            var query = _context.DocumentAcknowledgements.AsNoTracking().AsQueryable();
            if (!seeAll)
            {
                query = query.Where(row =>
                    row.SentBy == userId || row.RecipientUserId == userId);
            }

            var rows = await query
                .OrderByDescending(row => row.SentAt)
                .ToListAsync();

            var sharedDocuments = (await (
                from share in _context.Shares.AsNoTracking()
                join document in _context.Documents.AsNoTracking()
                    on share.DocumentId equals document.DocumentId
                where share.DocumentId.HasValue &&
                      share.SharedWithUserId.HasValue &&
                      (seeAll || share.SharedWithUserId == userId) &&
                      share.IsActive &&
                      share.CanView &&
                      (document.Status == "Published" ||
                       document.CurrentPublishedRevisionId != null)
                select new
                {
                    DocumentId = share.DocumentId!.Value,
                    RecipientUserId = share.SharedWithUserId!.Value,
                    share.SharedBy,
                    share.SharedAt,
                    document.DocumentName,
                    document.DocumentCode,
                    document.OwnerId,
                    document.CurrentPublishedRevisionId
                }).ToListAsync())
                .GroupBy(item => new { item.DocumentId, item.RecipientUserId })
                .Select(group => group.OrderByDescending(item => item.SharedAt).First())
                .Where(item =>
                    item.CurrentPublishedRevisionId.HasValue &&
                    !rows.Any(row =>
                        row.DocumentId == item.DocumentId &&
                        row.RecipientUserId == item.RecipientUserId &&
                        row.RevisionId == item.CurrentPublishedRevisionId))
                .ToList();

            var revisionIds = sharedDocuments
                .Where(item => item.CurrentPublishedRevisionId.HasValue)
                .Select(item => item.CurrentPublishedRevisionId!.Value)
                .Distinct()
                .ToList();
            var revisionNumbers = revisionIds.Count == 0
                ? new Dictionary<int, string>()
                : (await _context.DocumentRevisions.AsNoTracking()
                    .Where(revision => revisionIds.Contains(revision.RevisionId))
                    .Select(revision => new { revision.RevisionId, revision.RevisionNumber })
                    .ToListAsync())
                    .ToDictionary(
                        item => item.RevisionId,
                        item => item.RevisionNumber ?? "");

            var historyDocuments = await _context.Documents.AsNoTracking()
                .Where(document =>
                    document.CurrentPublishedRevisionId != null &&
                    (seeAll ||
                     document.OwnerId == userId ||
                     _context.Shares.Any(share =>
                         share.DocumentId == document.DocumentId &&
                         share.SharedWithUserId == userId &&
                         share.IsActive &&
                         share.CanView)))
                .Select(document => new
                {
                    document.DocumentId,
                    document.DocumentName,
                    document.DocumentCode,
                    document.OwnerId,
                    document.CurrentPublishedRevisionId
                })
                .ToListAsync();
            var historyIds = historyDocuments.Select(document => document.DocumentId).ToList();
            var supersededRevisions = historyIds.Count == 0
                ? new List<(int DocumentId, int RevisionId, string RevisionNumber, DateTime? PublishedAt, DateTime CreatedAt)>()
                : (await _context.DocumentRevisions.AsNoTracking()
                    .Where(revision =>
                        historyIds.Contains(revision.DocumentId) &&
                        revision.Status == "Superseded")
                    .Select(revision => new
                    {
                        revision.DocumentId,
                        revision.RevisionId,
                        revision.RevisionNumber,
                        revision.PublishedAt,
                        revision.CreatedAt
                    })
                    .ToListAsync())
                    .Select(revision => (
                        revision.DocumentId,
                        revision.RevisionId,
                        RevisionNumber: revision.RevisionNumber ?? "",
                        revision.PublishedAt,
                        revision.CreatedAt))
                    .ToList();
            var supersededIds = supersededRevisions.Select(revision => revision.RevisionId).ToHashSet();
            var historyShares = historyIds.Count == 0
                ? new List<(int DocumentId, int UserId, string UserName, int SharedBy, DateTime SharedAt)>()
                : (await (
                    from share in _context.Shares.AsNoTracking()
                    join user in _context.Users.AsNoTracking()
                        on share.SharedWithUserId equals user.UserId
                    where share.DocumentId.HasValue &&
                          historyIds.Contains(share.DocumentId.Value) &&
                          share.SharedWithUserId.HasValue &&
                          share.IsActive &&
                          share.CanView
                    select new
                    {
                        DocumentId = share.DocumentId!.Value,
                        user.UserId,
                        user.UName,
                        share.SharedBy,
                        share.SharedAt
                    }).ToListAsync())
                    .Select(share => (
                        share.DocumentId,
                        share.UserId,
                        UserName: share.UName ?? "",
                        share.SharedBy,
                        share.SharedAt))
                    .ToList();

            var documentIds = rows.Select(row => row.DocumentId)
                .Concat(sharedDocuments.Select(item => item.DocumentId))
                .Concat(supersededRevisions.Select(revision => revision.DocumentId))
                .Distinct()
                .ToList();
            if (documentIds.Count == 0) return Ok(Array.Empty<object>());

            var userIds = rows
                .SelectMany(row => new[] { row.SentBy, row.RecipientUserId })
                .Concat(sharedDocuments.SelectMany(item => new[] { item.SharedBy, item.OwnerId, item.RecipientUserId }))
                .Concat(historyDocuments.Select(document => document.OwnerId))
                .Concat(historyShares.SelectMany(share => new[] { share.UserId, share.SharedBy }))
                .Distinct()
                .ToList();
            var documents = await _context.Documents.AsNoTracking()
                .Where(document => documentIds.Contains(document.DocumentId))
                .Select(document => new
                {
                    document.DocumentId,
                    document.DocumentName,
                    document.DocumentCode,
                    document.DocumentSourceId,
                    document.DocumentTypeId
                })
                .ToListAsync();
            var typeIds = documents.Select(document => document.DocumentTypeId).Distinct().ToList();
            var typeNames = (await _context.DocumentTypes.AsNoTracking()
                .Where(type => typeIds.Contains(type.DocTypeId))
                .Select(type => new { type.DocTypeId, type.DocTypeCode, type.DocTypeName })
                .ToListAsync())
                .ToDictionary(
                    type => type.DocTypeId,
                    type => string.IsNullOrWhiteSpace(type.DocTypeName) ? type.DocTypeCode : type.DocTypeName);
            var people = await (
                from user in _context.Users.AsNoTracking()
                join dept in _context.Departments.AsNoTracking()
                    on user.DeptId equals dept.DeptId into departments
                from dept in departments.DefaultIfEmpty()
                join role in _context.Roles.AsNoTracking()
                    on user.RoleId equals role.RoleId into roles
                from role in roles.DefaultIfEmpty()
                join externalType in _context.ExternalTypes.AsNoTracking()
                    on user.ExternalTypId equals externalType.ExternalTypId into externalTypes
                from externalType in externalTypes.DefaultIfEmpty()
                where userIds.Contains(user.UserId)
                select new
                {
                    user.UserId,
                    user.UName,
                    user.UserType,
                    Department = dept == null ? "" : dept.DeptName,
                    RoleName = role == null ? "" : role.RoleName,
                    ExternalType = externalType == null ? "" : externalType.ExternalTypName
                }).ToListAsync();
            var remarksByUser = await RemarkTextByUser(documentIds);

            var payload = rows.Select(row =>
            {
                var document = documents.FirstOrDefault(item => item.DocumentId == row.DocumentId);
                var sender = people.FirstOrDefault(item => item.UserId == row.SentBy);
                var recipient = people.FirstOrDefault(item => item.UserId == row.RecipientUserId);
                return (object)new
                {
                    row.AcknowledgementId,
                    row.DocumentId,
                    documentName = document == null ? "" : document.DocumentName,
                    documentCode = document == null ? "" : document.DocumentCode,
                    row.RevisionId,
                    revisionNumber = row.RevisionNumber ?? "",
                    row.SentBy,
                    sentByName = sender == null ? "" : sender.UName,
                    senderDepartment = sender == null ? "" : sender.Department,
                    row.RecipientUserId,
                    recipientName = recipient == null ? "" : recipient.UName,
                    departmentName = recipient == null ? "" : recipient.Department,
                    row.Status,
                    row.SentAt,
                    row.AcknowledgedAt,
                    documentSource = document == null ? "" : AckSourceName(document.DocumentSourceId),
                    documentType = document != null && typeNames.TryGetValue(document.DocumentTypeId, out var typeName)
                        ? typeName
                        : "",
                    recipientUserType = recipient == null ? "" : (recipient.UserType ? "Internal" : "External"),
                    recipientRole = recipient == null
                        ? ""
                        : (recipient.UserType ? recipient.RoleName : recipient.ExternalType),
                    remarkIssued = row.RevisionId is int revisionId &&
                        remarksByUser.ContainsKey($"{row.DocumentId}:{revisionId}:{row.RecipientUserId}"),
                    remarkText = row.RevisionId is int remarkRevisionId &&
                        remarksByUser.TryGetValue($"{row.DocumentId}:{remarkRevisionId}:{row.RecipientUserId}", out var text)
                        ? text.Text
                        : "",
                    remarkAt = row.RevisionId is int notedRevisionId &&
                        remarksByUser.TryGetValue($"{row.DocumentId}:{notedRevisionId}:{row.RecipientUserId}", out var noted)
                        ? noted.At
                        : (DateTime?)null,
                    historical = row.RevisionId is int previousRevisionId &&
                        supersededIds.Contains(previousRevisionId)
                };
            }).ToList();

            foreach (var item in sharedDocuments)
            {
                int senderId = item.SharedBy > 0 ? item.SharedBy : item.OwnerId;
                int recipientId = item.RecipientUserId;
                var sender = people.FirstOrDefault(person => person.UserId == senderId);
                var recipient = people.FirstOrDefault(person => person.UserId == recipientId);
                string revisionNumber = "";
                if (item.CurrentPublishedRevisionId is int revisionId &&
                    revisionNumbers.TryGetValue(revisionId, out var number))
                {
                    revisionNumber = number;
                }
                payload.Add(new
                {
                    acknowledgementId = 0,
                    documentId = item.DocumentId,
                    documentName = item.DocumentName ?? "",
                    documentCode = item.DocumentCode ?? "",
                    revisionId = item.CurrentPublishedRevisionId,
                    revisionNumber,
                    sentBy = senderId,
                    sentByName = sender == null ? "" : sender.UName,
                    senderDepartment = sender == null ? "" : sender.Department,
                    recipientUserId = recipientId,
                    recipientName = recipient == null ? "" : recipient.UName,
                    departmentName = recipient == null ? "" : recipient.Department,
                    status = "Pending",
                    sentAt = item.SharedAt,
                    acknowledgedAt = (DateTime?)null,
                    remarkIssued = item.CurrentPublishedRevisionId is int sharedRevision &&
                        remarksByUser.ContainsKey($"{item.DocumentId}:{sharedRevision}:{recipientId}"),
                    remarkText = item.CurrentPublishedRevisionId is int sharedRevisionId &&
                        remarksByUser.TryGetValue($"{item.DocumentId}:{sharedRevisionId}:{recipientId}", out var sharedRemark)
                        ? sharedRemark.Text
                        : "",
                    remarkAt = item.CurrentPublishedRevisionId is int sharedNotedRevision &&
                        remarksByUser.TryGetValue($"{item.DocumentId}:{sharedNotedRevision}:{recipientId}", out var sharedNote)
                        ? sharedNote.At
                        : (DateTime?)null,
                    historical = false
                });
            }

            foreach (var revision in supersededRevisions)
            {
                var source = historyDocuments
                    .FirstOrDefault(item => item.DocumentId == revision.DocumentId);
                if (source == null) continue;
                var document = documents
                    .FirstOrDefault(item => item.DocumentId == revision.DocumentId);
                var recipients = historyShares
                    .Where(share => share.DocumentId == revision.DocumentId)
                    .GroupBy(share => share.UserId)
                    .Select(group => group.OrderByDescending(share => share.SharedAt).First());
                foreach (var share in recipients)
                {
                    if (!seeAll && source.OwnerId != userId && share.UserId != userId) continue;
                    if (rows.Any(row =>
                            row.DocumentId == revision.DocumentId &&
                            row.RecipientUserId == share.UserId &&
                            row.RevisionId == revision.RevisionId))
                        continue;

                    int senderId = share.SharedBy > 0 ? share.SharedBy : source.OwnerId;
                    var sender = people.FirstOrDefault(person => person.UserId == senderId);
                    var recipient = people.FirstOrDefault(person => person.UserId == share.UserId);
                    string remarkKey = $"{revision.DocumentId}:{revision.RevisionId}:{share.UserId}";
                    payload.Add(new
                    {
                        acknowledgementId = 0,
                        documentId = revision.DocumentId,
                        documentName = document == null ? source.DocumentName ?? "" : document.DocumentName,
                        documentCode = document == null ? source.DocumentCode ?? "" : document.DocumentCode,
                        revisionId = revision.RevisionId,
                        revisionNumber = revision.RevisionNumber,
                        sentBy = senderId,
                        sentByName = sender == null ? "" : sender.UName,
                        senderDepartment = sender == null ? "" : sender.Department,
                        recipientUserId = share.UserId,
                        recipientName = recipient == null ? share.UserName : recipient.UName,
                        departmentName = recipient == null ? "" : recipient.Department,
                        status = "Pending",
                        sentAt = revision.PublishedAt ?? revision.CreatedAt,
                        acknowledgedAt = (DateTime?)null,
                        remarkIssued = remarksByUser.ContainsKey(remarkKey),
                        remarkText = remarksByUser.TryGetValue(remarkKey, out var remark)
                            ? remark.Text
                            : "",
                        remarkAt = remarksByUser.TryGetValue(remarkKey, out var noted)
                            ? noted.At
                            : (DateTime?)null,
                        historical = true
                    });
                }
            }

            return Ok(payload);
        }

        [HttpPost("acknowledgements")]
        public async Task<IActionResult> SendAcknowledgement([FromBody] SendAcknowledgementRequest request)
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });
            if (request == null || request.DocumentId <= 0)
                return BadRequest(new { message = "Select a document." });

            var document = await _context.Documents
                .FirstOrDefaultAsync(item => item.DocumentId == request.DocumentId);
            if (document == null)
                return NotFound(new { message = "Document not found." });
            if (!await CanReadDocument(userId, document.DocumentId))
                return StatusCode(403, new { message = "You do not have access to this document." });

            var revision = document.CurrentPublishedRevisionId is int publishedId
                ? await _context.DocumentRevisions
                    .FirstOrDefaultAsync(item => item.RevisionId == publishedId)
                : null;
            if (revision == null ||
                !string.Equals(revision.Status, "Published", StringComparison.OrdinalIgnoreCase))
            {
                revision = await _context.DocumentRevisions
                    .Where(item =>
                        item.DocumentId == document.DocumentId &&
                        item.Status == "Published")
                    .OrderByDescending(item => item.RevisionId)
                    .FirstOrDefaultAsync();
            }
            bool documentPublished = string.Equals(
                document.Status, "Published", StringComparison.OrdinalIgnoreCase);
            if (revision == null && !documentPublished)
            {
                return BadRequest(new
                {
                    message = "Only a published document or revision can be sent for acknowledgement."
                });
            }

            var recipientIds = (request.RecipientIds ?? new List<int>())
                .Where(id => id > 0 && id != userId)
                .Distinct()
                .ToList();
            if (recipientIds.Count == 0)
                return BadRequest(new { message = "Select at least one user." });

            var known = await _context.Users
                .Where(user => recipientIds.Contains(user.UserId))
                .Select(user => user.UserId)
                .ToListAsync();
            if (known.Count != recipientIds.Count)
                return BadRequest(new { message = "One of the selected users was not found." });

            int? revisionId = revision?.RevisionId;
            var existing = (await _context.DocumentAcknowledgements
                .Where(row =>
                    row.DocumentId == document.DocumentId &&
                    recipientIds.Contains(row.RecipientUserId))
                .ToListAsync())
                .Where(row => row.RevisionId == revisionId)
                .ToList();
            foreach (var recipientId in recipientIds)
            {
                var row = existing.FirstOrDefault(item => item.RecipientUserId == recipientId);
                if (row == null)
                {
                    _context.DocumentAcknowledgements.Add(new DocumentAcknowledgement
                    {
                        DocumentId = document.DocumentId,
                        RevisionId = revisionId,
                        RevisionNumber = revision?.RevisionNumber,
                        SentBy = userId,
                        RecipientUserId = recipientId,
                        Status = "Pending",
                        SentAt = DateTime.UtcNow
                    });
                }
                else
                {
                    row.SentBy = userId;
                    row.RevisionNumber = revision?.RevisionNumber;
                    row.Status = "Pending";
                    row.SentAt = DateTime.UtcNow;
                    row.AcknowledgedAt = null;
                }
            }

            await _context.SaveChangesAsync();
            return Ok(new { message = "Acknowledgement sent." });
        }

        [HttpPost("acknowledgements/{id}/acknowledge")]
        public async Task<IActionResult> AcknowledgeDocument(int id)
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });

            var row = await _context.DocumentAcknowledgements
                .FirstOrDefaultAsync(item => item.AcknowledgementId == id);
            if (row == null)
                return NotFound(new { message = "Acknowledgement not found." });
            if (row.RecipientUserId != userId)
                return StatusCode(403, new { message = "Only the selected user can acknowledge this document." });

            row.Status = "Acknowledged";
            row.AcknowledgedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            var acknowledged = await _context.Documents.AsNoTracking()
                .Where(item => item.DocumentId == row.DocumentId)
                .Select(item => new { item.OwnerId, item.DocumentName, item.DocumentCode })
                .FirstOrDefaultAsync();
            if (acknowledged != null)
            {
                string who = await DisplayName(userId);
                await NotifyOwner(
                    acknowledged.OwnerId,
                    "Document acknowledged - DocuCore",
                    "<p>Hello,</p>" +
                    "<p><b>" + H(who) + "</b> acknowledged this document.</p>" +
                    DocumentLines(acknowledged.DocumentName, acknowledged.DocumentCode, row.RevisionNumber));
            }
            return Ok(new { message = "Document acknowledged." });
        }

        [HttpPost("acknowledgements/acknowledge-document/{documentId}")]
        public async Task<IActionResult> AcknowledgeSharedDocument(int documentId)
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });

            var document = await _context.Documents
                .FirstOrDefaultAsync(item => item.DocumentId == documentId);
            if (document == null)
                return NotFound(new { message = "Document not found." });
            if (!string.Equals(document.Status, "Published", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = "Only a published document can be acknowledged." });

            bool shared = await _context.Shares.AnyAsync(share =>
                share.DocumentId == document.DocumentId &&
                share.SharedWithUserId == userId &&
                share.IsActive &&
                share.CanView);
            var row = await _context.DocumentAcknowledgements
                .FirstOrDefaultAsync(item =>
                    item.DocumentId == document.DocumentId &&
                    item.RecipientUserId == userId);
            if (!shared && row == null)
                return StatusCode(403, new { message = "This document is not shared with you." });
            if (row != null &&
                string.Equals(row.Status, "Acknowledged", StringComparison.OrdinalIgnoreCase))
                return Ok(new { message = "Document acknowledged." });

            if (row == null)
            {
                var revision = document.CurrentPublishedRevisionId is int publishedId
                    ? await _context.DocumentRevisions.AsNoTracking()
                        .FirstOrDefaultAsync(item => item.RevisionId == publishedId)
                    : null;
                var share = await _context.Shares.AsNoTracking()
                    .Where(item =>
                        item.DocumentId == document.DocumentId &&
                        item.SharedWithUserId == userId &&
                        item.IsActive)
                    .OrderByDescending(item => item.SharedAt)
                    .FirstOrDefaultAsync();
                row = new DocumentAcknowledgement
                {
                    DocumentId = document.DocumentId,
                    RevisionId = revision?.RevisionId,
                    RevisionNumber = revision?.RevisionNumber,
                    SentBy = share != null && share.SharedBy > 0 ? share.SharedBy : document.OwnerId,
                    RecipientUserId = userId,
                    Status = "Acknowledged",
                    SentAt = share?.SharedAt ?? DateTime.UtcNow,
                    AcknowledgedAt = DateTime.UtcNow
                };
                _context.DocumentAcknowledgements.Add(row);
            }
            else
            {
                row.Status = "Acknowledged";
                row.AcknowledgedAt = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();
            string whoAcknowledged = await DisplayName(userId);
            await NotifyOwner(
                document.OwnerId,
                "Document acknowledged - DocuCore",
                "<p>Hello,</p>" +
                "<p><b>" + H(whoAcknowledged) + "</b> acknowledged this document.</p>" +
                DocumentLines(document.DocumentName, document.DocumentCode, row.RevisionNumber));
            return Ok(new { message = "Document acknowledged." });
        }

        [HttpPost("acknowledgements/{id}/remind")]
        public async Task<IActionResult> RemindAcknowledgement(int id)
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });

            var row = await _context.DocumentAcknowledgements
                .FirstOrDefaultAsync(item => item.AcknowledgementId == id);
            if (row == null)
                return NotFound(new { message = "Acknowledgement not found." });
            if (row.SentBy != userId)
                return StatusCode(403, new { message = "Only the sender can send this reminder." });
            if (string.Equals(row.Status, "Acknowledged", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = "This employee already acknowledged the document." });

            var person = await _context.Users.AsNoTracking()
                .Where(user => user.UserId == row.RecipientUserId)
                .Select(user => new { user.Email, user.UName })
                .FirstOrDefaultAsync();
            if (person == null || string.IsNullOrWhiteSpace(person.Email))
                return BadRequest(new { message = "That employee has no email address." });

            var document = await _context.Documents.AsNoTracking()
                .Where(item => item.DocumentId == row.DocumentId)
                .Select(item => new { item.DocumentName, item.DocumentCode })
                .FirstOrDefaultAsync();
            string? failure = await SendAcknowledgementReminder(
                person.Email.Trim(),
                document == null ? "" : document.DocumentName,
                document == null ? "" : document.DocumentCode);
            if (failure != null)
                return StatusCode(500, new { message = failure });
            return Ok(new { message = "Reminder sent." });
        }

        [HttpPost("acknowledgements/remind-user")]
        public async Task<IActionResult> RemindSharedUser([FromBody] RemindSharedUserRequest? request)
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "User not logged in." });
            if (request == null || request.DocumentId <= 0 || request.RecipientId <= 0)
                return BadRequest(new { message = "Select a document and a user." });

            var document = await _context.Documents
                .FirstOrDefaultAsync(item => item.DocumentId == request.DocumentId);
            if (document == null)
                return NotFound(new { message = "Document not found." });
            if (document.OwnerId != userId)
                return StatusCode(403, new { message = "Only the sender can send this reminder." });

            bool shared = await _context.Shares.AnyAsync(share =>
                share.DocumentId == document.DocumentId &&
                share.SharedWithUserId == request.RecipientId &&
                share.IsActive &&
                share.CanView);
            var row = await _context.DocumentAcknowledgements
                .FirstOrDefaultAsync(item =>
                    item.DocumentId == document.DocumentId &&
                    item.RecipientUserId == request.RecipientId);
            if (!shared && row == null)
                return BadRequest(new { message = "That user is not shared on this document." });
            if (row != null &&
                string.Equals(row.Status, "Acknowledged", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = "This user already acknowledged the document." });

            if (row == null)
            {
                var revision = document.CurrentPublishedRevisionId is int publishedId
                    ? await _context.DocumentRevisions.AsNoTracking()
                        .FirstOrDefaultAsync(item => item.RevisionId == publishedId)
                    : null;
                row = new DocumentAcknowledgement
                {
                    DocumentId = document.DocumentId,
                    RevisionId = revision?.RevisionId,
                    RevisionNumber = revision?.RevisionNumber,
                    SentBy = userId,
                    RecipientUserId = request.RecipientId,
                    Status = "Pending",
                    SentAt = DateTime.UtcNow
                };
                _context.DocumentAcknowledgements.Add(row);
                await _context.SaveChangesAsync();
            }

            var person = await _context.Users.AsNoTracking()
                .Where(user => user.UserId == request.RecipientId)
                .Select(user => new { user.Email })
                .FirstOrDefaultAsync();
            if (person == null || string.IsNullOrWhiteSpace(person.Email))
                return BadRequest(new { message = "That user has no email address." });

            string? failure = await SendAcknowledgementReminder(
                person.Email.Trim(),
                document.DocumentName,
                document.DocumentCode);
            if (failure != null)
                return StatusCode(500, new { message = failure });
            return Ok(new { message = "Reminder sent." });
        }

        private async Task<bool> CanReadDocument(int userId, int documentId)
        {
            if (userId == 0) return false;
            var document = await _context.Documents.AsNoTracking()
                .FirstOrDefaultAsync(item => item.DocumentId == documentId);
            if (document == null) return false;
            if (document.OwnerId == userId) return true;

            int roleId = await GetRoleId(userId);
            if (roleId is 1 or 2) return true;
            if (await HasPermission(userId, "View") &&
                await HasDocumentAccess(userId, document, "View"))
                return true;

            var folderIds = new HashSet<int>();
            if (document.FolderId.HasValue)
            {
                var folders = await _context.Folders.AsNoTracking()
                    .Select(folder => new { folder.FolderId, folder.ParentFolderId })
                    .ToListAsync();
                int? current = document.FolderId;
                while (current.HasValue && folderIds.Add(current.Value))
                {
                    current = folders
                        .FirstOrDefault(folder => folder.FolderId == current.Value)
                        ?.ParentFolderId;
                }
            }

            return await _context.Shares.AnyAsync(share =>
                share.IsActive &&
                share.SharedWithUserId == userId &&
                share.CanView &&
                (!share.ExpiresAt.HasValue || share.ExpiresAt > DateTime.UtcNow) &&
                (share.DocumentId == document.DocumentId ||
                 (share.FolderId.HasValue && folderIds.Contains(share.FolderId.Value))));
        }

        private async Task<bool> CanReadFolder(int userId, int folderId)
        {
            if (userId == 0) return false;
            var allowed = await AllowedFolderIds(userId);
            if (allowed == null) return true;
            return allowed.Contains(folderId);
        }

        private async Task<bool> CanReadFile(int userId, DocumentFile file)
        {
            if (!file.DocumentId.HasValue) return false;
            return await CanReadDocument(userId, file.DocumentId.Value);
        }

        private bool TryGetStoredFile(string storageKey, out string fullPath)
        {
            string storageRoot = Path.GetFullPath(
                Path.Combine(_environment.ContentRootPath, "DocuCoreStorage"));
            fullPath = Path.GetFullPath(Path.Combine(
                storageRoot,
                (storageKey ?? "").Replace('/', Path.DirectorySeparatorChar)));
            string relative = Path.GetRelativePath(storageRoot, fullPath);
            if (relative == ".." ||
                relative.StartsWith(".." + Path.DirectorySeparatorChar) ||
                Path.IsPathRooted(relative) ||
                !System.IO.File.Exists(fullPath))
            {
                fullPath = "";
                return false;
            }

            return true;
        }

        private async Task<IActionResult> SavePublishedRemark(
            Document document,
            int userId,
            string text)
        {
            if (document.OwnerId == userId)
                return BadRequest(new
                {
                    message = "The person who created this document cannot send remarks on it."
                });
            if (!await CanReadDocument(userId, document.DocumentId))
                return StatusCode(403, new { message = "You do not have access to this document." });

            DocumentRevision? published = null;
            if (document.CurrentPublishedRevisionId != null)
            {
                published = await _context.DocumentRevisions.FirstOrDefaultAsync(revision =>
                    revision.RevisionId == document.CurrentPublishedRevisionId &&
                    revision.DocumentId == document.DocumentId &&
                    revision.Status == "Published");
            }
            if (published == null)
            {
                published = await _context.DocumentRevisions
                    .Where(revision =>
                        revision.DocumentId == document.DocumentId &&
                        revision.Status == "Published")
                    .OrderByDescending(revision => revision.RevisionId)
                    .FirstOrDefaultAsync();
            }
            if (published == null)
                return BadRequest(new { message = "Only a published revision can receive remarks." });

            var review = await _context.DocumentReviews.FirstOrDefaultAsync(item =>
                item.DocumentId == document.DocumentId &&
                item.UserId == userId &&
                item.RevisionId == published.RevisionId);
            if (review == null)
            {
                review = new DocumentReview
                {
                    DocumentId = document.DocumentId,
                    RevisionId = published.RevisionId,
                    UserId = userId,
                    ReviewText = text,
                    Status = "Remark",
                    CreatedAt = DateTime.Now
                };
                _context.DocumentReviews.Add(review);
            }
            else
            {
                review.ReviewText = text;
                review.Status = "Remark";
                review.UpdatedAt = DateTime.Now;
            }
            await _context.SaveChangesAsync();

            var owner = await _context.Users.AsNoTracking()
                .Where(user => user.UserId == document.OwnerId)
                .Select(user => new { user.Email, user.UName })
                .FirstOrDefaultAsync();
            var sender = await _context.Users.AsNoTracking()
                .Where(user => user.UserId == userId)
                .Select(user => user.UName)
                .FirstOrDefaultAsync();
            string? emailFailure = null;
            if (owner == null || string.IsNullOrWhiteSpace(owner.Email))
                emailFailure = "The person who created this document has no email address.";
            else
                emailFailure = await SendRevisionRemark(
                    owner.Email.Trim(),
                    string.IsNullOrWhiteSpace(sender) ? "A user" : sender.Trim(),
                    document.DocumentName,
                    document.DocumentCode,
                    published.RevisionNumber,
                    text);

            return Ok(new
            {
                message = emailFailure == null
                    ? "Remarks sent."
                    : "Remarks saved. " + emailFailure,
                reviewId = review.ReviewId
            });
        }

        private async Task<string?> SendRevisionRemark(
            string email,
            string senderName,
            string documentName,
            string documentCode,
            string? revisionNumber,
            string remark)
        {
            await RecordNotices(
                new[] { email },
                "Revision remarks - DocuCore",
                senderName + " sent remarks on " + (documentName ?? "") +
                " (" + (documentCode ?? "") + "). " + remark);
            var emailSettings = _configuration.GetSection("EmailSettings");
            string? fromEmail = emailSettings["FromEmail"];
            string? smtpHost = emailSettings["SmtpHost"];
            string? smtpUsername = emailSettings["Username"];
            string? smtpPassword = emailSettings["Password"];
            if (string.IsNullOrWhiteSpace(fromEmail) ||
                string.IsNullOrWhiteSpace(smtpHost) ||
                !int.TryParse(emailSettings["SmtpPort"], out int smtpPort))
            {
                return "The creator could not be emailed because email is not configured.";
            }

            string safeSender = System.Net.WebUtility.HtmlEncode(senderName);
            string safeName = System.Net.WebUtility.HtmlEncode(documentName ?? "");
            string safeCode = System.Net.WebUtility.HtmlEncode(documentCode ?? "");
            string number = string.IsNullOrWhiteSpace(revisionNumber) ? "00" : revisionNumber.Trim();
            string safeRevision = System.Net.WebUtility.HtmlEncode(number);
            string safeRemark = System.Net.WebUtility.HtmlEncode(remark).Replace("\n", "<br/>");
            try
            {
                using var message = new System.Net.Mail.MailMessage();
                message.From = new System.Net.Mail.MailAddress(
                    fromEmail,
                    emailSettings["FromName"] ?? "DocuCore");
                message.To.Add(email);
                message.Subject = "Revision remarks - DocuCore";
                message.IsBodyHtml = true;
                message.Body =
                    "<p>Hello,</p>" +
                    "<p><b>" + safeSender + "</b> sent remarks on a published document.</p>" +
                    "<p><b>Document:</b> " + safeName + "<br/>" +
                    "<b>Code:</b> " + safeCode + "<br/>" +
                    "<b>Revision:</b> " + safeRevision + "</p>" +
                    "<p><b>Remarks:</b><br/>" + safeRemark + "</p>";
                using var smtp = new System.Net.Mail.SmtpClient(smtpHost, smtpPort);
                smtp.EnableSsl = true;
                smtp.Credentials = new System.Net.NetworkCredential(smtpUsername, smtpPassword);
                await smtp.SendMailAsync(message);
                return null;
            }
            catch
            {
                return "The creator could not be emailed.";
            }
        }

        private async Task<string?> SendVerificationReminder(
            string email,
            string documentName,
            string documentCode)
        {
            await RecordNotices(
                new[] { email },
                "Please verify this file - DocuCore",
                "Please verify " + (documentName ?? "") + " (" + (documentCode ?? "") + ").");
            var emailSettings = _configuration.GetSection("EmailSettings");
            string? fromEmail = emailSettings["FromEmail"];
            string? smtpHost = emailSettings["SmtpHost"];
            string? smtpUsername = emailSettings["Username"];
            string? smtpPassword = emailSettings["Password"];
            if (string.IsNullOrWhiteSpace(fromEmail) ||
                string.IsNullOrWhiteSpace(smtpHost) ||
                !int.TryParse(emailSettings["SmtpPort"], out int smtpPort))
            {
                return "Email is not configured.";
            }

            string safeName = System.Net.WebUtility.HtmlEncode(documentName ?? "");
            string safeCode = System.Net.WebUtility.HtmlEncode(documentCode ?? "");
            try
            {
                using var message = new System.Net.Mail.MailMessage();
                message.From = new System.Net.Mail.MailAddress(
                    fromEmail,
                    emailSettings["FromName"] ?? "DocuCore");
                message.To.Add(email);
                message.Subject = "Please verify this file - DocuCore";
                message.IsBodyHtml = true;
                message.Body =
                    "<p>Hello,</p>" +
                    "<p>This is a reminder. Please verify this file.</p>" +
                    "<p><b>Document:</b> " + safeName + "<br/>" +
                    "<b>Code:</b> " + safeCode + "</p>" +
                    "<p>Sign in to DocuCore, open My documents, then Pending verification, and verify the file.</p>";
                using var smtp = new System.Net.Mail.SmtpClient(smtpHost, smtpPort);
                smtp.EnableSsl = true;
                smtp.Credentials = new System.Net.NetworkCredential(smtpUsername, smtpPassword);
                await smtp.SendMailAsync(message);
                return null;
            }
            catch
            {
                return "The reminder email could not be sent.";
            }
        }

        private async Task<string?> SendAcknowledgementReminder(
            string email,
            string documentName,
            string documentCode)
        {
            await RecordNotices(
                new[] { email },
                "Please acknowledge this document - DocuCore",
                "Please acknowledge " + (documentName ?? "") + " (" + (documentCode ?? "") + ").");
            var emailSettings = _configuration.GetSection("EmailSettings");
            string? fromEmail = emailSettings["FromEmail"];
            string? smtpHost = emailSettings["SmtpHost"];
            string? smtpUsername = emailSettings["Username"];
            string? smtpPassword = emailSettings["Password"];
            if (string.IsNullOrWhiteSpace(fromEmail) ||
                string.IsNullOrWhiteSpace(smtpHost) ||
                !int.TryParse(emailSettings["SmtpPort"], out int smtpPort))
            {
                return "Email is not configured.";
            }

            string safeName = System.Net.WebUtility.HtmlEncode(documentName ?? "");
            string safeCode = System.Net.WebUtility.HtmlEncode(documentCode ?? "");
            try
            {
                using var message = new System.Net.Mail.MailMessage();
                message.From = new System.Net.Mail.MailAddress(
                    fromEmail,
                    emailSettings["FromName"] ?? "DocuCore");
                message.To.Add(email);
                message.Subject = "Please acknowledge this document - DocuCore";
                message.IsBodyHtml = true;
                message.Body =
                    "<p>Hello,</p>" +
                    "<p>This is a reminder. Please acknowledge this document.</p>" +
                    "<p><b>Document:</b> " + safeName + "<br/>" +
                    "<b>Code:</b> " + safeCode + "</p>" +
                    "<p>Sign in to DocuCore and open Document acknowledgement.</p>";
                using var smtp = new System.Net.Mail.SmtpClient(smtpHost, smtpPort);
                smtp.EnableSsl = true;
                smtp.Timeout = 20000;
                smtp.Credentials = new System.Net.NetworkCredential(smtpUsername, smtpPassword);
                await smtp.SendMailAsync(message);
                return null;
            }
            catch
            {
                return "The reminder email could not be sent.";
            }
        }

        private static string H(string? value) => System.Net.WebUtility.HtmlEncode(value ?? "");

        private static string DocumentLines(string? name, string? code, string? revision)
        {
            string number = string.IsNullOrWhiteSpace(revision) ? "" : revision.Trim();
            string revisionLine = number.Length == 0
                ? ""
                : "<br/><b>Revision:</b> " + H(number);
            return "<p><b>Document:</b> " + H(name) + "<br/>" +
                "<b>Code:</b> " + H(code) + revisionLine + "</p>";
        }

        private async Task<string> DisplayName(int userId)
        {
            string? name = await _context.Users.AsNoTracking()
                .Where(user => user.UserId == userId)
                .Select(user => user.UName)
                .FirstOrDefaultAsync();
            return string.IsNullOrWhiteSpace(name) ? "A user" : name.Trim();
        }

        private async Task<List<string>> ShareRecipientEmails(int documentId)
        {
            var ids = await _context.Shares.AsNoTracking()
                .Where(share =>
                    share.IsActive &&
                    share.CanView &&
                    share.DocumentId == documentId &&
                    share.SharedWithUserId.HasValue &&
                    (!share.ExpiresAt.HasValue || share.ExpiresAt > DateTime.UtcNow))
                .Select(share => share.SharedWithUserId!.Value)
                .Distinct()
                .ToListAsync();
            if (ids.Count == 0) return new List<string>();
            return await _context.Users.AsNoTracking()
                .Where(user => ids.Contains(user.UserId) && user.Status && user.Email != "")
                .Select(user => user.Email)
                .ToListAsync();
        }

        private async Task NotifyOwner(int ownerId, string subject, string html)
        {
            string? email = await _context.Users.AsNoTracking()
                .Where(user => user.UserId == ownerId && user.Status)
                .Select(user => user.Email)
                .FirstOrDefaultAsync();
            if (string.IsNullOrWhiteSpace(email)) return;
            await QueueNotice(new[] { email }, subject, html);
        }

        private async Task NotifyRole(int roleId, string subject, string html)
        {
            var emails = await _context.Users.AsNoTracking()
                .Where(user => user.RoleId == roleId && user.Status && user.Email != "")
                .Select(user => user.Email)
                .ToListAsync();
            await QueueNotice(emails, subject, html);
        }

        private async Task NotifyPublished(Document document, string? revisionNumber)
        {
            string lines = DocumentLines(document.DocumentName, document.DocumentCode, revisionNumber);
            string? ownerEmail = await _context.Users.AsNoTracking()
                .Where(user => user.UserId == document.OwnerId && user.Status)
                .Select(user => user.Email)
                .FirstOrDefaultAsync();
            if (!string.IsNullOrWhiteSpace(ownerEmail))
            {
                await QueueNotice(
                    new[] { ownerEmail },
                    "Your document was published - DocuCore",
                    "<p>Hello,</p>" +
                    "<p>Your document was published.</p>" +
                    lines +
                    "<p>Sign in to DocuCore to see it.</p>");
            }
            var shared = await ShareRecipientEmails(document.DocumentId);
            if (!string.IsNullOrWhiteSpace(ownerEmail))
            {
                shared = shared
                    .Where(email => !string.Equals(email, ownerEmail, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }
            await QueueNotice(
                shared,
                "A published document is ready - DocuCore",
                "<p>Hello,</p>" +
                "<p>A document shared with you was published. Sign in to DocuCore to read it.</p>" +
                lines);
        }

        private async Task QueueNotice(IEnumerable<string?> emails, string subject, string htmlBody)
        {
            var list = emails
                .Where(email => !string.IsNullOrWhiteSpace(email))
                .Select(email => email!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (list.Count == 0) return;

            await RecordNotices(list, subject, htmlBody);

            var emailSettings = _configuration.GetSection("EmailSettings");
            string? fromEmail = emailSettings["FromEmail"];
            string? smtpHost = emailSettings["SmtpHost"];
            string? smtpUsername = emailSettings["Username"];
            string? smtpPassword = emailSettings["Password"];
            string fromName = emailSettings["FromName"] ?? "DocuCore";
            if (string.IsNullOrWhiteSpace(fromEmail) ||
                string.IsNullOrWhiteSpace(smtpHost) ||
                !int.TryParse(emailSettings["SmtpPort"], out int smtpPort))
                return;

            _ = Task.Run(async () =>
            {
                foreach (var email in list)
                {
                    try
                    {
                        using var message = new System.Net.Mail.MailMessage();
                        message.From = new System.Net.Mail.MailAddress(fromEmail, fromName);
                        message.To.Add(email);
                        message.Subject = subject;
                        message.IsBodyHtml = true;
                        message.Body = htmlBody;
                        using var smtp = new System.Net.Mail.SmtpClient(smtpHost, smtpPort);
                        smtp.EnableSsl = true;
                        smtp.Timeout = 20000;
                        smtp.Credentials = new System.Net.NetworkCredential(smtpUsername, smtpPassword);
                        await smtp.SendMailAsync(message);
                    }
                    catch
                    {
                    }
                }
            });
        }

        private async Task RecordNotices(IEnumerable<string> emails, string subject, string htmlBody)
        {
            var wanted = emails
                .Where(email => !string.IsNullOrWhiteSpace(email))
                .Select(email => email.Trim().ToLowerInvariant())
                .Distinct()
                .ToList();
            if (wanted.Count == 0) return;

            var users = await _context.Users.AsNoTracking()
                .Where(user => user.Status && user.Email != "")
                .Select(user => new { user.UserId, user.Email })
                .ToListAsync();
            var ids = users
                .Where(user => wanted.Contains(user.Email.Trim().ToLowerInvariant()))
                .Select(user => user.UserId)
                .Distinct()
                .ToList();
            if (ids.Count == 0) return;

            string title = subject.Trim();
            const string suffix = " - DocuCore";
            if (title.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                title = title[..^suffix.Length].Trim();
            if (title.Length > 200) title = title[..200];
            string message = PlainNotice(htmlBody);
            if (message.Length > 1000) message = message[..1000];
            DateTime now = DateTime.Now;
            foreach (int id in ids)
            {
                _context.Notifications.Add(new Notification
                {
                    UserId = id,
                    Title = title,
                    Message = message,
                    IsRead = false,
                    CreatedAt = now
                });
            }
            await _context.SaveChangesAsync();
        }

        private static string PlainNotice(string html)
        {
            var text = new System.Text.StringBuilder();
            bool tag = false;
            string source = html
                .Replace("<br/>", "\n", StringComparison.OrdinalIgnoreCase)
                .Replace("<br />", "\n", StringComparison.OrdinalIgnoreCase)
                .Replace("</p>", "\n", StringComparison.OrdinalIgnoreCase);
            foreach (char c in source)
            {
                if (c == '<')
                {
                    tag = true;
                    continue;
                }
                if (c == '>')
                {
                    tag = false;
                    continue;
                }
                if (!tag) text.Append(c);
            }
            string plain = System.Net.WebUtility.HtmlDecode(text.ToString()).Trim();
            if (plain.StartsWith("Hello,", StringComparison.OrdinalIgnoreCase))
                plain = plain["Hello,".Length..].Trim();
            return plain;
        }

        private async Task<string?> EmailFileToRecipients(
            List<int> recipientIds,
            string documentName,
            string documentCode,
            bool corrected = false)
        {
            var emails = await _context.Users.AsNoTracking()
                .Where(user => recipientIds.Contains(user.UserId) && user.Status && user.Email != "")
                .Select(user => user.Email)
                .ToListAsync();
            string lines = DocumentLines(documentName, documentCode, null);
            await QueueNotice(
                emails,
                corrected
                    ? "Please verify the corrected file - DocuCore"
                    : "A file is waiting for your verification - DocuCore",
                corrected
                    ? "<p>Hello,</p>" +
                      "<p>A corrected file was uploaded. Please verify it again.</p>" +
                      lines +
                      "<p>Sign in to DocuCore, open My documents, then Pending verification. " +
                      "Write a review, or verify the file.</p>"
                    : "<p>Hello,</p>" +
                      "<p>A file was sent to you for verification.</p>" +
                      lines +
                      "<p>Sign in to DocuCore, open My documents, then Pending verification. " +
                      "Write a review, or verify the file.</p>");
            var emailSettings = _configuration.GetSection("EmailSettings");
            if (string.IsNullOrWhiteSpace(emailSettings["FromEmail"]) ||
                string.IsNullOrWhiteSpace(emailSettings["SmtpHost"]) ||
                !int.TryParse(emailSettings["SmtpPort"], out _))
            {
                return "The document was saved, but email is not configured.";
            }
            return null;
        }

        private async Task<string> AuditTargetName(string scope, int targetId)
        {
            if (scope == "Folder")
            {
                return await _context.Folders.AsNoTracking()
                    .Where(folder => folder.FolderId == targetId)
                    .Select(folder => folder.FolderName)
                    .FirstOrDefaultAsync() ?? $"folder {targetId}";
            }
            if (scope == "Document")
            {
                var name = await _context.Documents.AsNoTracking()
                    .Where(document => document.DocumentId == targetId)
                    .Select(document => document.DocumentName)
                    .FirstOrDefaultAsync();
                return string.IsNullOrWhiteSpace(name) ? $"document {targetId}" : name;
            }
            var typeName = await _context.DocumentTypes.AsNoTracking()
                .Where(type => type.DocTypeId == targetId)
                .Select(type => type.DocTypeName)
                .FirstOrDefaultAsync();
            return string.IsNullOrWhiteSpace(typeName) ? $"type {targetId}" : typeName;
        }

        [HttpGet("audit-log")]
        public async Task<IActionResult> GetAuditLog()
        {
            int userId = GetUserId();
            if (userId == 0)
                return Unauthorized(new { message = "Please login." });
            int roleId = await GetRoleId(userId);
            if (roleId is not (1 or 2))
                return StatusCode(403, new { message = "Only an admin or MD can view the audit log." });

            var rows = await _context.AuditLogs.AsNoTracking()
                .OrderByDescending(row => row.CreatedAt)
                .Take(400)
                .ToListAsync();
            var userIds = rows.Select(row => row.UserId).Where(id => id > 0).Distinct().ToList();
            var people = await _context.Users.AsNoTracking()
                .Where(user => userIds.Contains(user.UserId))
                .Select(user => new
                {
                    user.UserId,
                    RoleName = user.UserType
                        ? (user.Role != null ? user.Role.RoleName : "")
                        : (user.ExternalType != null ? user.ExternalType.ExternalTypName : "")
                })
                .ToListAsync();
            var roles = people.ToDictionary(person => person.UserId, person => person.RoleName ?? "");
            return Ok(rows.Select(row => new
            {
                row.AuditId,
                row.ActorName,
                actorRole = roles.TryGetValue(row.UserId, out var role) ? role : "",
                row.Action,
                row.Detail,
                row.CreatedAt
            }));
        }

        // Get logged-in user's ID from authentication claims
        private int GetUserId()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)
                         ?? User.FindFirstValue("UserId");

            return int.TryParse(userId, out int id) ? id : 0;
        }

        private async Task<List<int>?> AllowedFolderIds(int userId)
        {
            int roleId = await GetRoleId(userId);
            if (roleId is 1 or 2) return null;
            return (await VisibleFolderIds(userId)).ToList();
        }

        private async Task<HashSet<int>> VisibleFolderIds(int userId)
        {
            var folders = await LoadFolderLinks();
            var visible = await SharedFolderTree(userId);

            var ownedFolders = await _context.Documents.AsNoTracking()
                .Where(document => document.OwnerId == userId && document.FolderId.HasValue)
                .Select(document => document.FolderId!.Value)
                .ToListAsync();
            foreach (var folderId in ownedFolders)
                visible.Add(folderId);

            if (!await HasPermission(userId, "View"))
                return visible;

            var grants = await _context.DocumentAccess.AsNoTracking()
                .Where(access =>
                    access.UserId == userId &&
                    (access.ActionName == "View" ||
                     (access.Scope == "Folder" && access.ActionName == "Upload")))
                .Select(access => new { access.Scope, access.TargetId })
                .ToListAsync();

            var folderRoots = grants
                .Where(access => access.Scope == "Folder")
                .Select(access => access.TargetId);
            foreach (var folderId in ExpandDescendants(folderRoots, folders))
                visible.Add(folderId);

            var documentIds = grants
                .Where(access => access.Scope == "Document")
                .Select(access => access.TargetId)
                .ToList();
            if (documentIds.Count > 0)
            {
                var documentFolders = await _context.Documents.AsNoTracking()
                    .Where(document =>
                        documentIds.Contains(document.DocumentId) &&
                        document.FolderId.HasValue)
                    .Select(document => document.FolderId!.Value)
                    .ToListAsync();
                foreach (var folderId in documentFolders)
                    visible.Add(folderId);
            }

            var typeIds = grants
                .Where(access => access.Scope == "Type")
                .Select(access => access.TargetId)
                .ToList();
            if (typeIds.Count > 0)
            {
                var typeFolders = await _context.Documents.AsNoTracking()
                    .Where(document =>
                        typeIds.Contains(document.DocumentTypeId) &&
                        document.FolderId.HasValue)
                    .Select(document => document.FolderId!.Value)
                    .Distinct()
                    .ToListAsync();
                foreach (var folderId in typeFolders)
                    visible.Add(folderId);
            }

            return visible;
        }

        private async Task<List<(int Id, int? ParentId)>> LoadFolderLinks()
        {
            var rows = await _context.Folders.AsNoTracking()
                .Select(folder => new { folder.FolderId, folder.ParentFolderId })
                .ToListAsync();
            return rows.Select(folder => (folder.FolderId, folder.ParentFolderId)).ToList();
        }

        private static HashSet<int> ExpandDescendants(
            IEnumerable<int> roots,
            IReadOnlyList<(int Id, int? ParentId)> folders)
        {
            var allowed = new HashSet<int>(roots);
            var grew = true;
            while (grew)
            {
                grew = false;
                foreach (var folder in folders)
                {
                    if (folder.ParentId.HasValue &&
                        allowed.Contains(folder.ParentId.Value) &&
                        allowed.Add(folder.Id))
                    {
                        grew = true;
                    }
                }
            }

            return allowed;
        }

        private async Task<List<int>> AncestorFolderIds(int folderId)
        {
            var folders = await LoadFolderLinks();
            var ids = new List<int>();
            int? current = folderId;
            var guard = new HashSet<int>();
            while (current.HasValue && guard.Add(current.Value))
            {
                ids.Add(current.Value);
                current = folders
                    .FirstOrDefault(folder => folder.Id == current.Value)
                    .ParentId;
            }

            return ids;
        }

        private async Task<bool> CanOpenSharedFile(
            int userId,
            int ownerId,
            int? folderId,
            int documentId,
            int documentTypeId)
        {
            if (userId == ownerId) return true;
            int roleId = await GetRoleId(userId);
            if (roleId is 1 or 2) return true;
            if (!await HasPermission(userId, "View")) return false;
            if (folderId is int id &&
                (await FolderGrantCovers(userId, id, "View") ||
                 await FolderGrantCovers(userId, id, "Upload")))
                return true;
            return await _context.DocumentAccess.AnyAsync(access =>
                access.UserId == userId &&
                access.ActionName == "View" &&
                ((access.Scope == "Document" && access.TargetId == documentId) ||
                 (access.Scope == "Type" && access.TargetId == documentTypeId)));
        }

        private async Task<bool> FolderGrantCovers(int userId, int folderId, string actionName)
        {
            var ancestors = await AncestorFolderIds(folderId);
            if (ancestors.Count == 0) return false;
            return await _context.DocumentAccess.AnyAsync(access =>
                access.UserId == userId &&
                access.Scope == "Folder" &&
                access.ActionName == actionName &&
                ancestors.Contains(access.TargetId));
        }

        private async Task<bool> HasScopeAccess(int userId, string scope, int targetId, string actionName)
        {
            if (targetId <= 0) return false;
            return await _context.DocumentAccess.AnyAsync(access =>
                access.UserId == userId &&
                access.Scope == scope &&
                access.TargetId == targetId &&
                access.ActionName == actionName);
        }

        private async Task<bool> HasDocumentAccess(int userId, Document document, string actionName)
        {
            var ancestors = document.FolderId is int folderId
                ? await AncestorFolderIds(folderId)
                : new List<int>();
            return await _context.DocumentAccess.AnyAsync(access =>
                access.UserId == userId &&
                access.ActionName == actionName &&
                ((access.Scope == "Folder" && ancestors.Contains(access.TargetId)) ||
                 (access.Scope == "Document" && access.TargetId == document.DocumentId) ||
                 (access.Scope == "Type" && access.TargetId == document.DocumentTypeId)));
        }

        private async Task<bool> CanSaveFile(int userId, DocumentFile file)
        {
            if (!file.DocumentId.HasValue) return false;
            int roleId = await GetRoleId(userId);
            if (roleId is 1 or 2) return true;
            var document = await _context.Documents.AsNoTracking()
                .FirstOrDefaultAsync(item => item.DocumentId == file.DocumentId.Value);
            if (document == null) return false;
            if (document.OwnerId == userId && await HasPermission(userId, "Download"))
                return true;
            bool released = string.Equals(document.Status, "Approved", StringComparison.OrdinalIgnoreCase)
                || string.Equals(document.Status, "Published", StringComparison.OrdinalIgnoreCase);
            bool sharedDownload = released && await _context.Shares.AnyAsync(share =>
                share.IsActive &&
                share.SharedWithUserId == userId &&
                share.CanView &&
                share.DocumentId == document.DocumentId &&
                (!share.ExpiresAt.HasValue || share.ExpiresAt > DateTime.UtcNow));
            if (sharedDownload && await HasPermission(userId, "Download"))
                return true;
            return await HasPermission(userId, "View") &&
                await HasPermission(userId, "Download") &&
                await HasDocumentAccess(userId, document, "Download");
        }

        private async Task<bool> CanSeeCompanyAcks(int userId)
        {
            string role = await (
                from user in _context.Users.AsNoTracking()
                join roleRow in _context.Roles.AsNoTracking()
                    on user.RoleId equals roleRow.RoleId
                where user.UserId == userId
                select roleRow.RoleName
            ).FirstOrDefaultAsync() ?? "";
            return role.Equals("Admin", StringComparison.OrdinalIgnoreCase)
                || role.Equals("MD", StringComparison.OrdinalIgnoreCase)
                || role.Equals("MT", StringComparison.OrdinalIgnoreCase);
        }

        // Get logged-in user's role ID from database
        private async Task<int> GetRoleId(int userId)
        {
            return await _context.Users
                .Where(u => u.UserId == userId)
                .Select(u => u.RoleId ?? 0)
                .FirstOrDefaultAsync();
        }

        // Check action permission
        private async Task<bool> HasPermission(int userId, string actionName)
        {
            return await (
                from p in _context.Permissions
                join a in _context.Actions
                    on p.ActionId equals a.ActionId
                where p.UId == userId
                      && a.ActionName == actionName
                      && p.IsAllowed
                select p
            ).AnyAsync();
        }

        private async Task<Share?> FindExternalShare(string? accessToken)
        {
            if (!string.IsNullOrWhiteSpace(accessToken))
            {
                string tokenHash = Convert.ToHexString(
                    System.Security.Cryptography.SHA256.HashData(
                        System.Text.Encoding.UTF8.GetBytes(accessToken)));

                return await _context.Shares.FirstOrDefaultAsync(s =>
                    s.AccessTokenHash == tokenHash &&
                    s.IsActive &&
                    (!s.ExpiresAt.HasValue ||
                     s.ExpiresAt.Value > DateTime.UtcNow));
            }

            if (!TryGetVerifiedShareId(out int shareId))
                return null;

            return await _context.Shares.FirstOrDefaultAsync(s =>
                s.ShareId == shareId &&
                s.IsActive &&
                (!s.ExpiresAt.HasValue ||
                 s.ExpiresAt.Value > DateTime.UtcNow));
        }

        private string ShareZipPath(int shareId)
        {
            string storageRoot = Path.GetFullPath(
                Path.Combine(_environment.ContentRootPath, "DocuCoreStorage"));
            string folder = Path.Combine(storageRoot, "shares");
            Directory.CreateDirectory(folder);
            return Path.Combine(folder, shareId + ".zip");
        }

        private async Task CreateShareZip(Share share, string? password)
        {
            if (!share.DocumentId.HasValue || !share.RevisionId.HasValue)
                throw new InvalidOperationException("Document file not found.");

            var revision = await _context.DocumentRevisions
                .FirstOrDefaultAsync(r => r.RevisionId == share.RevisionId.Value);
            if (revision == null)
                throw new InvalidOperationException("Document revision not found.");

            var file = await _context.DocumentFiles.FirstOrDefaultAsync(f =>
                f.FileId == revision.FileId &&
                f.DocumentId == share.DocumentId.Value);
            if (file == null)
                throw new InvalidOperationException("Document file not found.");

            string storageRoot = Path.GetFullPath(
                Path.Combine(_environment.ContentRootPath, "DocuCoreStorage"));
            string filePath = Path.GetFullPath(Path.Combine(
                storageRoot,
                file.StorageKey.Replace('/', Path.DirectorySeparatorChar)));
            string relative = Path.GetRelativePath(storageRoot, filePath);
            if (relative == ".." ||
                relative.StartsWith(".." + Path.DirectorySeparatorChar) ||
                Path.IsPathRooted(relative) ||
                !System.IO.File.Exists(filePath))
            {
                throw new InvalidOperationException("Physical document file not found.");
            }

            string entryName = Path.GetFileName(file.FileName);
            if (string.IsNullOrWhiteSpace(entryName)) entryName = "document";

            var info = new FileInfo(filePath);
            await using var output = new FileStream(
                ShareZipPath(share.ShareId),
                FileMode.Create,
                FileAccess.Write);
            using var zip = new ZipOutputStream(output);
            zip.SetLevel(5);
            if (!string.IsNullOrWhiteSpace(password))
                zip.Password = password;

            zip.PutNextEntry(new ZipEntry(ZipEntry.CleanName(entryName))
            {
                DateTime = DateTime.Now,
                Size = info.Length
            });
            await using (var input = System.IO.File.OpenRead(filePath))
            {
                await input.CopyToAsync(zip);
            }
            zip.CloseEntry();
            zip.Finish();
        }

        private bool TryGetVerifiedShareId(out int shareId)
        {
            shareId = 0;

            if (!Request.Cookies.TryGetValue(
                "DocuCoreExternalAccess", out string? ticket))
                return false;

            try
            {
                string data =
                    _externalAccessProtector.Unprotect(ticket);

                string[] parts = data.Split('|');

                if (parts.Length != 2 ||
                    !int.TryParse(parts[0], out shareId) ||
                    !long.TryParse(parts[1], out long expiry))
                {
                    return false;
                }

                if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= expiry)
                {
                    shareId = 0;
                    return false;
                }

                return true;
            }
            catch
            {
                shareId = 0;
                return false;
            }
        }
    }

}

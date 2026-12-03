using System.ComponentModel.DataAnnotations;

namespace dmc_software.Models
{
    public class Tables
    {
        public class Roles
        {
            [Key]
            public int RoleId { get; set; }
            public string RoleName { get; set; } = null!;
        }
        public class ExternalType
        {
            [Key]
            public int ExternalTypId { get; set; }
            public string ExternalTypName { get; set; } = null!;
        }
        public class Departments
        {
            [Key]
            public int DeptId { get; set; }
            public string DeptCode { get; set; } = null!;
            public string DeptName { get; set; } = null!;
            public bool Status { get; set; }
        }
        public class Users
        {
            [Key]
            public int UserId { get; set; }
            public string? EmployeeId { get; set; }

            public string UName { get; set; } = null!;
            public string Email { get; set; } = null!;
            public string Password { get; set; } = null!;

            // 1 = Internal, 0 = External
            public bool UserType { get; set; }

            public int? DeptId { get; set; }
            public string? OrganizationName { get; set; }

            public int? RoleId { get; set; }
            public int? ExternalTypId { get; set; }

            public bool Status { get; set; } = true;

            public DateTime CreateAt { get; set; }

            public Departments? Department { get; set; }
            public Roles? Role { get; set; }
            public ExternalType? ExternalType { get; set; }
        }
        public class Actions
        {
            [Key]
            public int ActionId { get; set; }

            public string ActionName { get; set; } = null!;
        }
        public class Permissions
        {
            [Key]
            public int PId { get; set; }

            public int UId { get; set; }

            public int ActionId { get; set; }

            public bool IsAllowed { get; set; }

        }
        public class DocumentTypes
        {
            [Key]
            public int DocTypeId { get; set; }

            public string DocTypeCode { get; set; } = null!;

            public string DocTypeName { get; set; } = null!;

            public int DeptId { get; set; }

            public bool Status { get; set; } = true;
        }
        public class Folder
        {
            public int FolderId { get; set; }
            public string FolderName { get; set; } 
            public int? ParentFolderId { get; set; }
            public int CreatedBy { get; set; }
            public DateTime CreatedAt { get; set; }
        }
        public class Document
        {
            public int DocumentId { get; set; }
            public string DocumentName { get; set; } 
            public string DocumentCode { get; set; } 
            public string? PsCode { get; set; }
            public string? Description { get; set; }

            public int DocumentTypeId { get; set; }
            public int DocumentSourceId { get; set; }

            public int DeptId { get; set; }
            public int OwnerId { get; set; }
            public int? FolderId { get; set; }

            public string Status { get; set; }
            public DateTime? EffectiveDate { get; set; }
            public int? CurrentPublishedRevisionId { get; set; }
            public DateTime CreatedAt { get; set; } 
            public DateTime? UpdatedAt { get; set; }
        }
        public class DocumentFile
        {
            public int FileId { get; set; }
            public int? DocumentId { get; set; }
            public int? FolderId { get; set; }

            public string FileName { get; set; } 
            public string StorageKey { get; set; } 
            public string? ContentType { get; set; }
            public long FileSize { get; set; }

            public int UploadedBy { get; set; }
            public DateTime UploadedAt { get; set; } 
        }
        public class DocumentRevision
        {
            public int RevisionId { get; set; }
            public int DocumentId { get; set; }
            public int FileId { get; set; }

            public string RevisionNumber { get; set; } 
            public string? RevisionDescription { get; set; }

            public string Status { get; set; }

            public int CreatedBy { get; set; }
            public DateTime CreatedAt { get; set; } 

            public int? ApprovedBy { get; set; }
            public DateTime? ApprovedAt { get; set; }

            public int? PublishedBy { get; set; }
            public DateTime? PublishedAt { get; set; }
        }
        public class DocumentAcknowledgement
        {
            public int AcknowledgementId { get; set; }
            public int DocumentId { get; set; }
            public int? RevisionId { get; set; }
            public string? RevisionNumber { get; set; }
            public int SentBy { get; set; }
            public int RecipientUserId { get; set; }
            public string Status { get; set; } = "Pending";
            public DateTime SentAt { get; set; }
            public DateTime? AcknowledgedAt { get; set; }
        }
        public class DocumentReview
        {
            public int ReviewId { get; set; }
            public int DocumentId { get; set; }
            public int? RevisionId { get; set; }
            public int UserId { get; set; }
            public string ReviewText { get; set; } = "";
            public string Status { get; set; } = "Pending";
            public DateTime CreatedAt { get; set; }
            public DateTime? UpdatedAt { get; set; }
        }
        public class Share
        {
            public int ShareId { get; set; }

            public int? FolderId { get; set; }
            public int? DocumentId { get; set; }

            public int SharedBy { get; set; }
            // Internal or external recipient
            public int? SharedWithUserId { get; set; }
            public string? RecipientEmail { get; set; }
            // External sharing security
            public string? AccessTokenHash { get; set; }

            public bool CanView { get; set; } = true;
            public bool CanDownload { get; set; } = false;

            public DateTime SharedAt { get; set; }
            public DateTime? ExpiresAt { get; set; }
            public int? RevisionId { get; set; }
            public string? AccessPasswordHash { get; set; }
            public bool IsActive { get; set; } = true;
        }

        public class DocumentAccess
        {
            public int AccessId { get; set; }
            public int UserId { get; set; }
            public string Scope { get; set; } = "";
            public int TargetId { get; set; }
            public string ActionName { get; set; } = "";
        }

        public class Notification
        {
            public int NotificationId { get; set; }
            public int UserId { get; set; }
            public string Title { get; set; } = "";
            public string Message { get; set; } = "";
            public bool IsRead { get; set; }
            public DateTime CreatedAt { get; set; }
        }

        public class AuditLog
        {
            [Key]
            public int AuditId { get; set; }
            public int UserId { get; set; }
            public string ActorName { get; set; } = "";
            public string Action { get; set; } = "";
            public string Detail { get; set; } = "";
            public DateTime CreatedAt { get; set; }
        }


    }

}

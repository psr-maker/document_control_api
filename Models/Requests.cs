namespace dmc_software.Models
{
    public class Requests
    {
        public class RoleRequest
        {
            public string RoleName { get; set; } = null!;
        }

        public class DepartmentRequest
        {
            public string DeptCode { get; set; } = null!;
            public string DeptName { get; set; } = null!;
            public bool Status { get; set; } = true;
        }

        public class ExternalTypeRequest
        {
          
            public string ExternalTypName { get; set; } = null!;
        }

        public class UserRequest
        {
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
        }

        public class LoginRequest
        {
            public string Email { get; set; }
            public string Password { get; set; }
        }

        public class DeleteUserRequest
        {
            public string AdminPassword { get; set; } = null!;
        }

        public class UpdateUserRequest
        {
            public string UName { get; set; } = null!;
            public string Email { get; set; } = null!;

            public bool UserType { get; set; }

            public string? EmployeeId { get; set; }
            public int? DeptId { get; set; }
            public int? RoleId { get; set; }

            public string? OrganizationName { get; set; }
            public int? ExternalTypId { get; set; }

            public bool Status { get; set; }
        }

        public class ChangePasswordRequest
        {
            public string AdminPassword { get; set; } = null!;
            public string NewPassword { get; set; } = null!;
            public string ConfirmPassword { get; set; } = null!;
        }

        public class ActionRequest
        {
            public string ActionName { get; set; } = null!;
        }
     
        public class BulkPermissionRequest
        {
            public List<UserPermissionRequest> Users { get; set; } 
        }

        public class UserPermissionRequest
        {
            public int UserId { get; set; }

            public List<PermissionRequest> Permissions { get; set; } 
        }

        public class PermissionRequest
        {
            public int ActionId { get; set; }
            public bool IsAllowed { get; set; }
        }

        public class DocumentTypeRequest
        {
            public string DocTypeCode { get; set; } = null!;
            public string DocTypeName { get; set; } = null!;
            public int DeptId { get; set; }
            public bool Status { get; set; } = true;
        }

        public class SaveDocumentAccessRequest
        {
            public List<int> UserIds { get; set; } = new();
            public string Scope { get; set; } = "";
            public int TargetId { get; set; }
            public List<string> Actions { get; set; } = new();
        }

        public class CreateFolderRequest
        {
            public string FolderName { get; set; } = string.Empty;
            public int? ParentFolderId { get; set; }
            public int CreatedBy { get; set; }
        }
       
        public class CreateDocumentRequest
        {
            public string DocumentName { get; set; } = null!;
            public string DocumentCode { get; set; } = null!;
            public string? PsCode { get; set; }
            public string? Description { get; set; }

            public int DocumentTypeId { get; set; }
            public int DocumentSourceId { get; set; }

            public int DeptId { get; set; }
            public int CreatedBy { get; set; }

            public int? FolderId { get; set; }

            public DateTime? EffectiveDate { get; set; }

            public IFormFile? File { get; set; }

            public List<int>? RecipientIds { get; set; }

            public class UploadDocumentFileRequest
            {
                public int DocumentId { get; set; }
                public int UploadedBy { get; set; }
                public bool ForRevision { get; set; }
                public IFormFile? File { get; set; }
            }

        }

        public class CreateShareRequest
        {
            public int? FolderId { get; set; }
            public int? DocumentId { get; set; }
            public int? RevisionId { get; set; }

            public int? SharedWithUserId { get; set; }
            public string? RecipientEmail { get; set; }

            public bool CanView { get; set; } = true;
            public bool CanDownload { get; set; } = false;
            public string? AccessPassword { get; set; }
            public DateTime? ExpiresAt { get; set; }
        }

        public class VerifyExternalPasswordRequest
        {
            public string AccessToken { get; set; }
            public string Password { get; set; }
        }

        public class CreateRevisionRequest
        {
            public int FileId { get; set; }
            public string? RevisionDescription { get; set; }
        }

        public class SaveDocumentReviewRequest
        {
            public string ReviewText { get; set; } = "";
        }

        public class UpdateDocumentRequest
        {
            public string DocumentName { get; set; } = null!;
            public string DocumentCode { get; set; } = null!;
            public string? PsCode { get; set; }
            public string? Description { get; set; }
            public int DocumentSourceId { get; set; }
            public int DeptId { get; set; }
            public int DocumentTypeId { get; set; }
            public DateTime? EffectiveDate { get; set; }
            public int? FolderId { get; set; }
            public List<int>? RecipientIds { get; set; }
        }

        public class SendAcknowledgementRequest
        {
            public int DocumentId { get; set; }
            public List<int>? RecipientIds { get; set; }
        }

        public class SubmitDocumentRequest
        {
            public List<int>? RecipientIds { get; set; }
            public bool ReplaceShareList { get; set; }
        }

        public class RemindSharedUserRequest
        {
            public int DocumentId { get; set; }
            public int RecipientId { get; set; }
        }
    }
}

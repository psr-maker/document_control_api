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
    }
}

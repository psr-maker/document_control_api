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
    }
   
}
